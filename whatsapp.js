// ============================================================
//  whatsapp.js  —  Baileys WhatsApp client (singleton + events)
// ============================================================
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { EventEmitter } from 'node:events';
import { createRequire } from 'node:module';
import {
  makeWASocket,
  useMultiFileAuthState,
  DisconnectReason,
  fetchLatestBaileysVersion,
  jidNormalizedUser,
} from '@whiskeysockets/baileys';
import qrcode from 'qrcode-terminal';
import pino from 'pino';

const require = createRequire(import.meta.url);
const QRCode = require('qrcode-terminal/vendor/QRCode/index.js');
const QRErrorCorrectLevel = require('qrcode-terminal/vendor/QRCode/QRErrorCorrectLevel.js');

const PROJECT_ROOT = path.dirname(fileURLToPath(import.meta.url));
const DATA_DIR = process.env.APP_DATA_DIR ? path.resolve(process.env.APP_DATA_DIR) : PROJECT_ROOT;
const AUTH_DIR = path.join(DATA_DIR, 'auth_info_baileys');

// Suppress Baileys' internal verbose logging (keep our own logs clean)
const logger = pino({ level: 'silent' });

export const whatsappEvents = new EventEmitter();

let sock = null;
let isReady = false;
let currentState = 'stopped';
let connectedJid = '';
let reconnectTimer = null;
let pendingResolve = null;
let isStopping = false;
let consoleLogging = true;
const jidCache = new Map();

function emitLog(level, message) {
  whatsappEvents.emit('log', { level, message });
}

function emitStatus() {
  whatsappEvents.emit('status', getWhatsAppStatus());
}

/**
 * Generates a binary QR matrix (array of '0'/'1' strings per row) for GUI rendering.
 */
export function generateQrMatrix(text) {
  const qr = new QRCode(-1, QRErrorCorrectLevel.L);
  qr.addData(text);
  qr.make();
  return qr.modules.map(row => row.map(cell => (cell ? '1' : '0')).join(''));
}

/**
 * Returns whether a saved WhatsApp multi-file auth session exists.
 */
export function hasSavedWhatsAppSession() {
  return fs.existsSync(path.join(AUTH_DIR, 'creds.json'));
}

/**
 * Returns current WhatsApp connection state snapshot.
 */
export function getWhatsAppStatus() {
  return {
    state: currentState,
    accountJid: connectedJid,
    isReady,
    hasSavedSession: hasSavedWhatsAppSession(),
  };
}

/**
 * Clears cached phone/group JID resolutions.
 */
export function clearJidCache() {
  jidCache.clear();
}

/**
 * Initialises the Baileys socket, handles reconnection, and resolves once connected.
 */
export async function connectWhatsApp(options = {}) {
  const { exitOnLogout = true, printQrInConsole = true } = options;
  consoleLogging = printQrInConsole;

  if (reconnectTimer) {
    clearTimeout(reconnectTimer);
    reconnectTimer = null;
  }

  isStopping = false;
  currentState = 'connecting';
  emitStatus();

  const { state, saveCreds } = await useMultiFileAuthState(AUTH_DIR);
  const { version } = await fetchLatestBaileysVersion();

  return new Promise((resolve) => {
    let resolved = false;
    pendingResolve = (val) => {
      if (!resolved) {
        resolved = true;
        pendingResolve = null;
        resolve(val);
      }
    };

    const startSocket = () => {
      if (isStopping) {
        pendingResolve?.(null);
        return;
      }

      isReady = false;
      sock = makeWASocket({
        version,
        logger,
        auth: state,
        printQRInTerminal: false,  // We handle QR ourselves below
        browser: ['EmailBot', 'Chrome', '1.0.0'],
      });

      sock.ev.on('creds.update', saveCreds);

      sock.ev.on('connection.update', ({ connection, lastDisconnect, qr }) => {
        if (isStopping) return;

        if (qr) {
          currentState = 'qr';
          const matrix = generateQrMatrix(qr);
          whatsappEvents.emit('qr', { qr, matrix });
          emitStatus();

          if (printQrInConsole) {
            console.log('\n📱  Scan this QR code with WhatsApp on your phone:\n');
            qrcode.generate(qr, { small: true });
            console.log('\n(Go to WhatsApp → Linked Devices → Link a Device)\n');
          }
        }

        if (connection === 'close') {
          isReady = false;
          if (isStopping) return;

          const statusCode = lastDisconnect?.error?.output?.statusCode;

          if (statusCode === DisconnectReason.connectionReplaced) {
            currentState = 'stopped';
            const msg = 'WhatsApp connection was replaced by another running instance. Stop any other bot window first.';
            if (printQrInConsole) console.error(`❌  ${msg}`);
            emitLog('error', msg);
            emitStatus();
            pendingResolve?.(null);
            return;
          }

          if (statusCode === DisconnectReason.loggedOut) {
            currentState = 'logged_out';
            const msg = 'Logged out from WhatsApp. Unlink/reset WhatsApp session and scan a new QR code.';
            if (printQrInConsole) console.error(`❌  ${msg}`);
            emitLog('error', msg);
            emitStatus();
            if (exitOnLogout) {
              process.exit(1);
            } else {
              pendingResolve?.(null);
            }
            return;
          }

          currentState = 'reconnecting';
          const msg = `Connection closed (${statusCode ?? 'unknown'}). Reconnecting in 5s...`;
          if (printQrInConsole) console.log(`⚠️  ${msg}`);
          emitLog('warn', msg);
          emitStatus();
          reconnectTimer = setTimeout(startSocket, 5000);
        }

        if (connection === 'open') {
          isReady = true;
          connectedJid = sock.user?.id ? jidNormalizedUser(sock.user.id) : 'unknown';
          currentState = 'open';
          const msg = `WhatsApp connected! (Account: ${connectedJid})`;
          if (printQrInConsole) console.log(`✅  ${msg}\n`);
          emitLog('info', msg);
          emitStatus();
          pendingResolve?.(sock);
        }
      });
    };

    startSocket();
  });
}

/**
 * Cleanly disconnects the active WhatsApp socket without wiping saved auth creds.
 */
export async function disconnectWhatsApp() {
  isStopping = true;
  if (reconnectTimer) {
    clearTimeout(reconnectTimer);
    reconnectTimer = null;
  }
  isReady = false;
  currentState = 'stopped';
  connectedJid = '';
  jidCache.clear();

  const oldSock = sock;
  sock = null;
  if (oldSock) {
    try {
      oldSock.ev?.removeAllListeners();
      oldSock.end(undefined);
    } catch {
      // Ignore socket teardown errors
    }
  }

  pendingResolve?.(null);
  emitStatus();
}

/**
 * Disconnects and deletes saved WhatsApp session files so user can link another device.
 */
export async function resetWhatsAppSession() {
  await disconnectWhatsApp();
  fs.rmSync(AUTH_DIR, { recursive: true, force: true });
  emitStatus();
}

/**
 * Lists all participating WhatsApp groups for the connected account.
 */
export async function listWhatsAppGroups() {
  if (!sock || !isReady) {
    throw new Error('WhatsApp must be connected before loading groups.');
  }
  const groups = await sock.groupFetchAllParticipating();
  return Object.values(groups)
    .map(g => ({
      id: g.id,
      subject: g.subject || '(Unnamed Group)',
      size: g.participants?.length || 0,
    }))
    .sort((a, b) => a.subject.localeCompare(b.subject));
}

/**
 * Resolves a WhatsApp group name to its @g.us JID.
 */
async function resolveGroupJid(groupName) {
  const cacheKey = `group:${groupName.toLowerCase()}`;
  if (jidCache.has(cacheKey)) return jidCache.get(cacheKey);

  const groups = await sock.groupFetchAllParticipating();
  const groupList = Object.values(groups);
  const match = groupList.find(
    g => g.subject?.trim().toLowerCase() === groupName.trim().toLowerCase()
  );

  if (!match) {
    const available = groupList.map(g => `"${g.subject}"`).join(', ') || 'none';
    throw new Error(`WhatsApp group "${groupName}" not found. Available groups: ${available}`);
  }

  jidCache.set(cacheKey, match.id);
  return match.id;
}

/**
 * Resolves a phone number to its exact WhatsApp JID (handles country-specific formatting like Brazil's 9th digit).
 */
async function resolveNumberJid(toNumber) {
  if (jidCache.has(toNumber)) return jidCache.get(toNumber);

  try {
    const [result] = await sock.onWhatsApp(toNumber);
    if (result?.exists && result.jid) {
      jidCache.set(toNumber, result.jid);
      return result.jid;
    }
  } catch {
    // Fall back below if onWhatsApp lookup fails
  }

  // If sending to yourself, fall back to the connected account's own JID
  const fallback = sock.user?.id
    ? jidNormalizedUser(sock.user.id)
    : `${toNumber}@s.whatsapp.net`;
  jidCache.set(toNumber, fallback);
  return fallback;
}

/**
 * Sends a text message to a WhatsApp group (if groupName is set) or a phone number.
 * @param {string} toNumber - e.g. "5511999998888" (no @s.whatsapp.net needed)
 * @param {string} text
 * @param {string} [groupName] - Optional WhatsApp group name
 */
export async function sendMessage(toNumber, text, groupName = '') {
  if (!sock || !isReady) {
    throw new Error('WhatsApp is not connected yet');
  }
  const jid = groupName
    ? await resolveGroupJid(groupName)
    : await resolveNumberJid(toNumber);

  await sock.sendMessage(jid, { text });
  const msg = `Sent to ${groupName ? `group "${groupName}" (${jid})` : jid}`;
  if (consoleLogging) console.log(`   📤  ${msg}`);
  emitLog('info', msg);
}
