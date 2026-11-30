// ============================================================
//  index.js  —  Main entry point
// ============================================================
import { config } from './config.js';
import { connectWhatsApp, sendMessage } from './whatsapp.js';
import { fetchNewEmails } from './emailReader.js';
import { setLastUid } from './db.js';

/**
 * Formats a single email into a WhatsApp message string.
 */
function formatEmail(account, email) {
  const lines = [
    `📧 *[${account.label}]*`,
    `👤 *From:* ${email.from}`,
    `📌 *Subject:* ${email.subject}`,
    `🕐 *Date:* ${email.date}`,
    ``,
    email.snippet ? `_${email.snippet}${email.snippet.length >= 300 ? '…' : ''}_` : '_(no preview)_',
  ];
  return lines.join('\n');
}

/**
 * Checks all accounts for new emails and sends them to WhatsApp.
 */
async function pollAllAccounts() {
  console.log(`🔍  Checking ${config.accounts.length} email account(s)...`);

  for (const account of config.accounts) {
    try {
      console.log(`   🔎  Checking ${account.label}...`);
      const { forwarded, filtered } = await fetchNewEmails(
        account,
        config.maxEmailsPerPoll,
        config.filters
      );

      if (forwarded.length === 0 && filtered.length === 0) {
        console.log(`   ✉️  ${account.label}: No new emails.`);
        continue;
      }

      console.log(
        `   ✉️  ${account.label}: ${forwarded.length} email(s) to forward, ${filtered.length} filtered.`
      );

      const ordered = [
        ...forwarded.map(email => ({ ...email, _filtered: false })),
        ...filtered.map(email => ({ ...email, _filtered: true })),
      ].sort((a, b) => a.uid - b.uid);

      for (const email of ordered) {
        if (email._filtered) {
          console.log(`   🚫  ${account.label}: Filtered "${email.subject}" (${email.reason})`);
          setLastUid(account.email, email.uid);
          continue;
        }

        const text = formatEmail(account, email);
        await sendMessage(config.myNumber, text, config.groupName);
        setLastUid(account.email, email.uid);

        // Small delay between messages to avoid flooding
        await new Promise(r => setTimeout(r, 1000));
      }
    } catch (err) {
      console.error(`   ❌  ${account.label}: Error — ${err.message}`);
    }
  }

  console.log(`⏳  Next check in ${config.pollIntervalMs / 1000}s\n`);
}

/**
 * Main startup sequence.
 */
async function main() {
  console.log('═══════════════════════════════════════');
  console.log('  📬  WhatsApp Email Bot  —  Starting  ');
  console.log('═══════════════════════════════════════\n');
  console.log(`Accounts : ${config.accounts.map(a => a.label).join(', ')}`);
  console.log(`Poll every: ${config.pollIntervalMs / 1000}s`);
  console.log(`Send to   : ${config.groupName ? `Group "${config.groupName}"` : config.myNumber}\n`);

  // Wait until WhatsApp is fully connected before polling emails
  await connectWhatsApp();

  // Run immediately, then repeat on interval
  await pollAllAccounts();
  setInterval(pollAllAccounts, config.pollIntervalMs);
}

main().catch(err => {
  console.error('Fatal error:', err);
  process.exit(1);
});
