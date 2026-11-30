// ============================================================
//  whatsapp.js  —  Baileys WhatsApp client (singleton)
// ============================================================
import {
  makeWASocket,
  useMultiFileAuthState,
  DisconnectReason,
  fetchLatestBaileysVersion,
  jidNormalizedUser,
} from '@whiskeysockets/baileys';
import qrcode from 'qrcode-terminal';
import pino from 'pino';

// Suppress Baileys' internal verbose logging (keep our own logs clean)
const logger = pino({ level: 'silent' });

let sock = null;
let isReady = false;
const jidCache = new Map();

/**
 * Initialises the Baileys socket, handles reconnection, and resolves once connected.
 */
export async function connectWhatsApp() {
  const { state, saveCreds } = await useMultiFileAuthState('auth_info_baileys');
  const { version } = await fetchLatestBaileysVersion();

  return new Promise((resolve) => {
    let resolved = false;

    const startSocket = () => {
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
        if (qr) {
          console.log('\n📱  Scan this QR code with WhatsApp on your phone:\n');
          qrcode.generate(qr, { small: true });
          console.log('\n(Go to WhatsApp → Linked Devices → Link a Device)\n');
        }

        if (connection === 'close') {
          isReady = false;
          const statusCode = lastDisconnect?.error?.output?.statusCode;
          const shouldReconnect = statusCode !== DisconnectReason.loggedOut;
          console.log(`⚠️  Connection closed (${statusCode}). Reconnecting: ${shouldReconnect}`);
          if (shouldReconnect) {
            setTimeout(startSocket, 5000);  // Retry after 5 s
          } else {
            console.error('❌  Logged out from WhatsApp. Delete auth_info_baileys/ and restart.');
            process.exit(1);
          }
        }

        if (connection === 'open') {
          isReady = true;
          const myJid = sock.user?.id ? jidNormalizedUser(sock.user.id) : 'unknown';
          console.log(`✅  WhatsApp connected! (Account: ${myJid})\n`);
          if (!resolved) {
            resolved = true;
            resolve(sock);
          }
        }
      });
    };

    startSocket();
  });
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
  console.log(`   📤  Sent to ${groupName ? `group "${groupName}" (${jid})` : jid}`);
}
