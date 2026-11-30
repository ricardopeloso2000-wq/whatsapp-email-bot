// ============================================================
//  configStore.js  —  Dynamic .env reader and writer
// ============================================================
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import dotenv from 'dotenv';

export const PROJECT_ROOT = path.dirname(fileURLToPath(import.meta.url));
export const DEFAULT_ENV_PATH = path.join(PROJECT_ROOT, '.env');

/**
 * Formats a value for safe .env serialization.
 */
function formatEnvVal(value) {
  const str = String(value ?? '');
  if (
    str.length === 0 ||
    /[#"\r\n]/.test(str) ||
    /^\s|\s$/.test(str)
  ) {
    const escaped = str
      .replace(/\\/g, '\\\\')
      .replace(/"/g, '\\"')
      .replace(/\r/g, '\\r')
      .replace(/\n/g, '\\n');
    return `"${escaped}"`;
  }
  return str;
}

/**
 * Parses .env from disk without throwing if missing or unconfigured.
 */
export function loadConfig(envPath = DEFAULT_ENV_PATH) {
  let raw = {};
  if (fs.existsSync(envPath)) {
    const content = fs.readFileSync(envPath, 'utf8');
    raw = dotenv.parse(content);
  }

  const accounts = [];
  let n = 1;
  while (raw[`ACCOUNT_${n}_EMAIL`] !== undefined) {
    const email = (raw[`ACCOUNT_${n}_EMAIL`] || '').trim();
    if (email.length > 0) {
      accounts.push({
        label: (raw[`ACCOUNT_${n}_LABEL`] || `Account ${n}`).trim(),
        email,
        password: raw[`ACCOUNT_${n}_PASSWORD`] || '',
        host: (raw[`ACCOUNT_${n}_HOST`] || 'imap.gmail.com').trim() || 'imap.gmail.com',
        port: parseInt(raw[`ACCOUNT_${n}_PORT`] || '993', 10) || 993,
        tls: raw[`ACCOUNT_${n}_TLS`] !== 'false',
      });
    }
    n++;
  }

  const pollIntervalMs = Math.max(
    15000,
    parseInt(raw.POLL_INTERVAL_MS || '120000', 10) || 120000
  );
  const maxEmailsPerPoll = Math.max(
    1,
    parseInt(raw.MAX_EMAILS_PER_POLL || '5', 10) || 5
  );

  return {
    myNumber: (raw.WHATSAPP_MY_NUMBER || '').trim(),
    groupName: (raw.WHATSAPP_GROUP_NAME || '').trim(),
    pollIntervalMs,
    maxEmailsPerPoll,
    accounts,
  };
}

/**
 * Persists config object cleanly back to .env.
 */
export function saveConfig(cfg, envPath = DEFAULT_ENV_PATH) {
  const myNumber = (cfg?.myNumber || '').trim();
  const groupName = (cfg?.groupName || '').trim();
  const pollIntervalMs = Math.max(15000, parseInt(cfg?.pollIntervalMs || 120000, 10) || 120000);
  const maxEmailsPerPoll = Math.max(1, parseInt(cfg?.maxEmailsPerPoll || 5, 10) || 5);
  const accounts = Array.isArray(cfg?.accounts) ? cfg.accounts : [];

  const lines = [
    '# ============================================================',
    '#  WhatsApp Email Bot — Environment Variables',
    '#  Managed by WhatsAppEmailBot / .env',
    '# ============================================================',
    '',
    '# --- WhatsApp Delivery ---',
    `WHATSAPP_MY_NUMBER=${formatEnvVal(myNumber)}`,
    groupName
      ? `WHATSAPP_GROUP_NAME=${formatEnvVal(groupName)}`
      : '# WHATSAPP_GROUP_NAME=',
    '',
    '# --- Email Accounts ---',
  ];

  accounts.forEach((acc, idx) => {
    const num = idx + 1;
    const host = (acc.host || 'imap.gmail.com').trim() || 'imap.gmail.com';
    const port = parseInt(acc.port || 993, 10) || 993;
    const tls = acc.tls !== false;

    lines.push('');
    lines.push(`# Account ${num}`);
    lines.push(`ACCOUNT_${num}_LABEL=${formatEnvVal((acc.label || `Account ${num}`).trim())}`);
    lines.push(`ACCOUNT_${num}_EMAIL=${formatEnvVal((acc.email || '').trim())}`);
    lines.push(`ACCOUNT_${num}_PASSWORD=${formatEnvVal(acc.password || '')}`);
    if (host !== 'imap.gmail.com' || port !== 993) {
      lines.push(`ACCOUNT_${num}_HOST=${formatEnvVal(host)}`);
      lines.push(`ACCOUNT_${num}_PORT=${port}`);
    }
    if (!tls) {
      lines.push(`ACCOUNT_${num}_TLS=false`);
    }
  });

  lines.push('');
  lines.push('# --- Polling Settings ---');
  lines.push(`POLL_INTERVAL_MS=${pollIntervalMs}`);
  lines.push(`MAX_EMAILS_PER_POLL=${maxEmailsPerPoll}`);
  lines.push('');

  fs.writeFileSync(envPath, lines.join('\n'), 'utf8');
}
