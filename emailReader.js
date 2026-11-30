// ============================================================
//  emailReader.js  —  IMAP polling for one Gmail account
// ============================================================
import imaps from 'imap-simple';
import { simpleParser } from 'mailparser';
import { getLastUid } from './db.js';
import { evaluateEmail, extractEmailAddress } from './emailFilter.js';

/**
 * Strips HTML tags and collapses whitespace to get a plain-text snippet.
 */
function htmlToText(html) {
  return html
    .replace(/<style[\s\S]*?<\/style>/gi, '')
    .replace(/<[^>]+>/g, ' ')
    .replace(/\s+/g, ' ')
    .trim();
}

/**
 * Searches IMAP for matching UIDs without downloading any message bodies.
 */
function searchUids(connection, criteria) {
  return new Promise((resolve, reject) => {
    connection.imap.search(criteria, (err, uids) => {
      if (err) reject(err);
      else resolve(uids || []);
    });
  });
}

/**
 * Fetches new unseen emails from a single account since last run.
 * @param {object} account - { label, email, password, host, port, tls }
 * @param {number} maxEmails - Maximum messages to evaluate
 * @param {object} [filterConfig] - Optional filter configuration
 * @returns {Promise<{ forwarded: Array, filtered: Array }>}
 */
export async function fetchNewEmails(account, maxEmails, filterConfig) {
  const imapConfig = {
    imap: {
      user: account.email,
      password: account.password,
      host: account.host,
      port: account.port,
      tls: account.tls,
      tlsOptions: { rejectUnauthorized: false },
      authTimeout: 10000,
    },
  };

  let connection;
  try {
    connection = await imaps.connect(imapConfig);
    connection.on('error', (err) => {
      // Gmail may close the TLS socket with EPIPE/ECONNRESET during logout
      if (err?.code === 'EPIPE' || err?.code === 'ECONNRESET') return;
      console.error(`   ⚠️  ${account.label}: IMAP socket error — ${err.message}`);
    });

    await connection.openBox('INBOX');

    const lastUid = getLastUid(account.email);

    // Search for UNSEEN messages with UID greater than the last seen one
    const searchCriteria = lastUid > 0
      ? [['UID', `${lastUid + 1}:*`], 'UNSEEN']
      : ['UNSEEN'];

    // Step 1: Fetch only UIDs first so large inboxes don't download every unread email body
    const allUids = await searchUids(connection, searchCriteria);
    const targetUids = allUids
      .filter(uid => uid > lastUid)
      .sort((a, b) => a - b)
      .slice(-maxEmails);

    if (targetUids.length === 0) {
      return { forwarded: [], filtered: [] };
    }

    // Step 2: Download full bodies only for the selected UIDs (at most maxEmails)
    const fetchOptions = {
      bodies: [''],    // Full RFC822 message
      markSeen: false, // Don't mark as read
      struct: true,
    };

    const messages = await connection.search([['UID', targetUids.join(',')]], fetchOptions);
    messages.sort((a, b) => a.attributes.uid - b.attributes.uid);

    const forwarded = [];
    const filtered = [];

    for (const msg of messages) {
      const rawPart = msg.parts.find(p => p.which === '');
      if (!rawPart) continue;

      const parsed = await simpleParser(rawPart.body);

      const fromName = parsed.from?.text || 'Unknown sender';
      const senderEmail = extractEmailAddress(parsed.from) || extractEmailAddress(fromName);
      const subject = parsed.subject || '(no subject)';
      let snippet = '';

      if (parsed.text) {
        snippet = parsed.text.slice(0, 300).replace(/\s+/g, ' ').trim();
      } else if (parsed.html) {
        snippet = htmlToText(parsed.html).slice(0, 300);
      }

      const emailData = {
        from: fromName,
        senderEmail,
        subject,
        snippet,
        date: parsed.date ? parsed.date.toLocaleString('pt-BR') : '',
        uid: msg.attributes.uid,
      };

      const verdict = evaluateEmail(
        {
          from: parsed.from || fromName,
          senderEmail,
          subject: parsed.subject ?? subject,
          text: parsed.text || snippet,
          html: parsed.html,
          headers: parsed.headers,
        },
        filterConfig
      );

      if (verdict.pass) {
        forwarded.push(emailData);
      } else {
        filtered.push({ ...emailData, reason: verdict.reason });
      }
    }

    return { forwarded, filtered };
  } finally {
    try {
      connection?.end();
    } catch {
      // Ignore errors when closing an already-ended socket
    }
  }
}
