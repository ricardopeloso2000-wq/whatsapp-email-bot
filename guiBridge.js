// ============================================================
//  guiBridge.js  —  JSON-lines stdin/stdout IPC controller
// ============================================================
import fs from 'node:fs';
import readline from 'node:readline';
import util from 'node:util';
import { DATA_DIR, loadConfig, saveConfig } from './configStore.js';
import { fetchNewEmails } from './emailReader.js';
import { evaluateEmail } from './emailFilter.js';
import { setLastUid, resetAllUids } from './db.js';
import {
  whatsappEvents,
  connectWhatsApp,
  disconnectWhatsApp,
  resetWhatsAppSession,
  listWhatsAppGroups,
  clearJidCache,
  getWhatsAppStatus,
  hasSavedWhatsAppSession,
  sendMessage,
} from './whatsapp.js';

fs.mkdirSync(DATA_DIR, { recursive: true });
process.chdir(DATA_DIR);

const IPC_PREFIX = '@@IPC@@';

function sendEvent(type, data) {
  process.stdout.write(`${IPC_PREFIX}${JSON.stringify({ type, data })}\n`);
}

function sendLog(level, message) {
  sendEvent('log', { level, message: String(message ?? '').trim() });
}

// Route stray console output from libraries through structured IPC logs
console.log = (...args) => sendLog('info', util.format(...args));
console.warn = (...args) => sendLog('warn', util.format(...args));
console.error = (...args) => sendLog('error', util.format(...args));

let botRunning = false;
let isPolling = false;
let pollTimer = null;
let totalForwarded = 0;
let totalFiltered = 0;
let lastCheckTime = null;
let nextCheckAt = null;

function buildStatusPayload() {
  const wa = getWhatsAppStatus();
  const cfg = loadConfig();
  return {
    botRunning,
    waState: wa.state,
    accountJid: wa.accountJid,
    isPolling,
    hasSavedSession: wa.hasSavedSession,
    totalForwarded,
    totalFiltered,
    lastCheckTime,
    nextCheckAt: pollTimer ? nextCheckAt : null,
    pollIntervalMs: cfg.pollIntervalMs,
  };
}

function clearPollTimer() {
  if (pollTimer) {
    clearInterval(pollTimer);
    pollTimer = null;
  }
  nextCheckAt = null;
}

function schedulePollTimer(intervalMs) {
  clearPollTimer();
  nextCheckAt = Date.now() + intervalMs;
  pollTimer = setInterval(() => {
    nextCheckAt = Date.now() + intervalMs;
    runPollCycle().catch(err => sendLog('error', `Poll error: ${err.message}`));
  }, intervalMs);
}

function formatEmail(account, email) {
  const lines = [
    `📧 *[${account.label}]*`,
    `👤 *From:* ${email.from}`,
    `📌 *Subject:* ${email.subject}`,
    `🕐 *Date:* ${email.date}`,
    '',
    email.snippet ? `_${email.snippet}${email.snippet.length >= 300 ? '…' : ''}_` : '_(no preview)_',
  ];
  return lines.join('\n');
}

async function runPollCycle() {
  if (isPolling || !getWhatsAppStatus().isReady || !botRunning) return;

  const cfg = loadConfig();
  if (cfg.accounts.length === 0) {
    sendLog('warn', 'No email accounts configured.');
    return;
  }

  isPolling = true;
  sendEvent('status', buildStatusPayload());
  sendLog('info', `Checking ${cfg.accounts.length} email account(s)...`);

  try {
    for (const account of cfg.accounts) {
      if (!botRunning || !getWhatsAppStatus().isReady) break;

      try {
        sendLog('info', `Checking ${account.label}...`);
        const { forwarded, filtered } = await fetchNewEmails(
          account,
          cfg.maxEmailsPerPoll,
          cfg.filters
        );

        if (forwarded.length === 0 && filtered.length === 0) {
          sendLog('info', `${account.label}: No new emails.`);
          continue;
        }

        sendLog(
          'info',
          `${account.label}: ${forwarded.length} email(s) to forward, ${filtered.length} filtered.`
        );

        const ordered = [
          ...forwarded.map(email => ({ ...email, _filtered: false })),
          ...filtered.map(email => ({ ...email, _filtered: true })),
        ].sort((a, b) => a.uid - b.uid);

        for (const email of ordered) {
          if (!botRunning || !getWhatsAppStatus().isReady) break;

          if (email._filtered) {
            setLastUid(account.email, email.uid);
            totalFiltered += 1;
            sendEvent('email_filtered', {
              time: new Date().toLocaleTimeString('pt-BR'),
              accountLabel: account.label,
              from: email.from,
              senderEmail: email.senderEmail,
              subject: email.subject,
              reason: email.reason,
            });
            sendLog('info', `${account.label}: Filtered "${email.subject}" (${email.reason})`);
            continue;
          }

          const text = formatEmail(account, email);
          await sendMessage(cfg.myNumber, text, cfg.groupName);
          setLastUid(account.email, email.uid);

          totalForwarded += 1;
          sendEvent('email_forwarded', {
            time: new Date().toLocaleTimeString('pt-BR'),
            accountLabel: account.label,
            from: email.from,
            subject: email.subject,
            date: email.date,
          });

          await new Promise(r => setTimeout(r, 1000));
        }
      } catch (err) {
        sendLog('error', `${account.label}: ${err.message}`);
      }
    }

    lastCheckTime = new Date().toLocaleTimeString('pt-BR');
  } finally {
    isPolling = false;
    sendEvent('status', buildStatusPayload());
    if (botRunning) {
      sendLog('info', `Next check in ${Math.round(cfg.pollIntervalMs / 1000)}s`);
    }
  }
}

function startBot() {
  if (botRunning) return;

  const cfg = loadConfig();
  if (cfg.accounts.length === 0 || (!cfg.myNumber && !cfg.groupName)) {
    sendEvent('error_notice', {
      message: 'Please add at least one email account and a WhatsApp number or group in Settings first.',
    });
    return;
  }

  botRunning = true;
  sendEvent('status', buildStatusPayload());
  sendLog('info', `Starting bot (${cfg.accounts.map(a => a.label).join(', ')})...`);

  connectWhatsApp({ exitOnLogout: false, printQrInConsole: false }).catch(err => {
    botRunning = false;
    clearPollTimer();
    sendLog('error', `WhatsApp connection error: ${err.message}`);
    sendEvent('status', buildStatusPayload());
  });
}

async function stopBot() {
  botRunning = false;
  clearPollTimer();
  await disconnectWhatsApp();
  sendEvent('status', buildStatusPayload());
  sendLog('info', 'Bot stopped.');
}

whatsappEvents.on('qr', ({ matrix }) => {
  sendEvent('qr', { matrix });
});

whatsappEvents.on('log', ({ level, message }) => {
  sendLog(level, message);
});

whatsappEvents.on('status', ({ state }) => {
  if (state === 'open' && botRunning) {
    const cfg = loadConfig();
    schedulePollTimer(cfg.pollIntervalMs);
    sendEvent('status', buildStatusPayload());
    runPollCycle().catch(err => sendLog('error', `Poll error: ${err.message}`));
    return;
  }

  if (state === 'logged_out' || (state === 'stopped' && botRunning)) {
    botRunning = false;
    clearPollTimer();
  }

  sendEvent('status', buildStatusPayload());
});

async function handleCommand(msg) {
  const { cmd, payload } = msg || {};

  switch (cmd) {
    case 'init': {
      const cfg = loadConfig();
      sendEvent('config', cfg);
      sendEvent('status', buildStatusPayload());

      if (
        payload?.autoStart === true &&
        cfg.accounts.length > 0 &&
        (cfg.myNumber || cfg.groupName) &&
        hasSavedWhatsAppSession()
      ) {
        startBot();
      }
      break;
    }

    case 'start_bot': {
      startBot();
      break;
    }

    case 'stop_bot': {
      await stopBot();
      break;
    }

    case 'poll_now': {
      if (!botRunning || !getWhatsAppStatus().isReady) {
        sendEvent('error_notice', {
          message: 'Bot must be running and connected to WhatsApp before checking emails.',
        });
        break;
      }
      runPollCycle().catch(err => sendLog('error', `Poll error: ${err.message}`));
      break;
    }

    case 'save_config': {
      saveConfig(payload);
      clearJidCache();
      const updated = loadConfig();
      sendEvent('config', updated);
      sendLog('info', 'Settings saved to .env');
      if (botRunning && getWhatsAppStatus().isReady) {
        schedulePollTimer(updated.pollIntervalMs);
      }
      sendEvent('status', buildStatusPayload());
      break;
    }

    case 'test_filter': {
      const cfg = loadConfig();
      const filterConfig = payload?.filters
        ? { ...cfg.filters, ...payload.filters }
        : cfg.filters;
      const sampleEmail = {
        from: payload?.from || '',
        subject: payload?.subject || '',
        text: payload?.snippet || '',
        snippet: payload?.snippet || '',
      };
      const result = evaluateEmail(sampleEmail, filterConfig);
      sendEvent('filter_test_result', result);
      break;
    }

    case 'reset_stats': {
      totalForwarded = 0;
      totalFiltered = 0;
      sendEvent('stats_reset', { totalForwarded, totalFiltered });
      sendEvent('status', buildStatusPayload());
      sendLog('info', 'Session statistics counters reset.');
      break;
    }

    case 'list_groups': {
      try {
        const groups = await listWhatsAppGroups();
        sendEvent('groups', { groups });
      } catch (err) {
        sendEvent('error_notice', { message: err.message });
      }
      break;
    }

    case 'reset_whatsapp': {
      botRunning = false;
      clearPollTimer();
      await resetWhatsAppSession();
      sendEvent('status', buildStatusPayload());
      sendLog('info', 'WhatsApp session unlinked. Click Start Bot to scan a new QR code.');
      break;
    }

    case 'reset_uid_state': {
      resetAllUids();
      sendLog('info', 'Cleared seen-email UID history (state.json).');
      break;
    }

    case 'shutdown': {
      botRunning = false;
      clearPollTimer();
      await disconnectWhatsApp();
      process.exit(0);
      break;
    }

    default:
      sendLog('warn', `Unknown command: ${cmd}`);
  }
}

const rl = readline.createInterface({
  input: process.stdin,
  crlfDelay: Infinity,
});

rl.on('line', (line) => {
  const trimmed = line.trim();
  if (!trimmed) return;
  try {
    const parsed = JSON.parse(trimmed);
    handleCommand(parsed).catch(err => {
      sendEvent('error_notice', { message: err.message });
    });
  } catch (err) {
    sendLog('error', `Invalid IPC command: ${err.message}`);
  }
});

rl.on('close', async () => {
  botRunning = false;
  clearPollTimer();
  await disconnectWhatsApp();
  process.exit(0);
});
