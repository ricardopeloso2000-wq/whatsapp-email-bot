// ============================================================
//  emailReader.js  —  IMAP polling for one Gmail account
// ============================================================
import imaps from 'imap-simple';
import { simpleParser } from 'mailparser';
import { getLastUid, setLastUid } from './db.js';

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
 * Fetches new unseen emails from a single account since last run.
 * @param {object} account - { label, email, password, host, port, tls }
 * @param {number} maxEmails - Maximum messages to return
 * @returns {Promise<Array>} Array of { from, subject, snippet, date }
 */
export async function fetchNewEmails(account, maxEmails) {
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
    await connection.openBox('INBOX');

    const lastUid = getLastUid(account.email);

    // Search for UNSEEN messages with UID greater than the last seen one
    const searchCriteria = lastUid > 0
      ? [['UID', `${lastUid + 1}:*`], 'UNSEEN']
      : ['UNSEEN'];

    const fetchOptions = {
      bodies: ['HEADER', 'TEXT', ''],  // '' fetches the full RFC822
      markSeen: false,                  // Don't mark as read
      struct: true,
    };

    const messages = await connection.search(searchCriteria, fetchOptions);

    // Sort by UID ascending, take only the last N
    const toProcess = messages
      .sort((a, b) => a.attributes.uid - b.attributes.uid)
      .slice(-maxEmails);

    const results = [];

    for (const msg of toProcess) {
      // Parse full raw email
      const rawPart = msg.parts.find(p => p.which === '');
      if (!rawPart) continue;

      const parsed = await simpleParser(rawPart.body);

      const fromName = parsed.from?.text || 'Unknown sender';
      const subject = parsed.subject || '(no subject)';
      let snippet = '';

      if (parsed.text) {
        snippet = parsed.text.slice(0, 300).replace(/\s+/g, ' ').trim();
      } else if (parsed.html) {
        snippet = htmlToText(parsed.html).slice(0, 300);
      }

      results.push({
        from: fromName,
        subject,
        snippet,
        date: parsed.date ? parsed.date.toLocaleString('pt-BR') : '',
        uid: msg.attributes.uid,
      });
    }

    // Update the stored UID to the highest we've seen
    if (toProcess.length > 0) {
      const maxUid = Math.max(...toProcess.map(m => m.attributes.uid));
      setLastUid(account.email, maxUid);
    }

    return results;
  } finally {
    connection?.end();
  }
}
