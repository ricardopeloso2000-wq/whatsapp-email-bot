// ============================================================
//  whatsapp.js  —  Baileys WhatsApp client (singleton)
// ============================================================
import {
  makeWASocket,
  useMultiFileAuthState,
  DisconnectReason,
  fetchLatestBaileysVersion,
} from '@whiskeysockets/baileys';
import { Boom } from '@hapi/boom';
import qrcode from 'qrcode-terminal';
import pino from 'pino';

// Suppress Baileys' internal verbose logging (keep our own logs clean)
const logger = pino({ level: 'silent' });

let sock = null;

/**
 * Initialises the Baileys socket and handles reconnection.
 * Returns a connected socket. Call once at startup.
 */
export async function connectWhatsApp() {
  const { state, saveCreds } = await useMultiFileAuthState('auth_info_baileys');
  const { version } = await fetchLatestBaileysVersion();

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
      const statusCode = new Boom(lastDisconnect?.error)?.output?.statusCode;
      const shouldReconnect = statusCode !== DisconnectReason.loggedOut;
      console.log(`⚠️  Connection closed (${statusCode}). Reconnecting: ${shouldReconnect}`);
      if (shouldReconnect) {
        setTimeout(connectWhatsApp, 5000);  // Retry after 5 s
      } else {
        console.error('❌  Logged out from WhatsApp. Delete auth_info_baileys/ and restart.');
        process.exit(1);
      }
    }

    if (connection === 'open') {
      console.log('✅  WhatsApp connected!\n');
    }
  });

  return sock;
}

/**
 * Sends a text message to the bot owner's number.
 * @param {string} toNumber - e.g. "5511999998888" (no @s.whatsapp.net needed)
 * @param {string} text
 */
export async function sendMessage(toNumber, text) {
  if (!sock) throw new Error('WhatsApp socket not initialised');
  const jid = `${toNumber}@s.whatsapp.net`;
  await sock.sendMessage(jid, { text });
}
