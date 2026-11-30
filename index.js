// ============================================================
//  index.js  —  Main entry point
// ============================================================
import { config } from './config.js';
import { connectWhatsApp, sendMessage } from './whatsapp.js';
import { fetchNewEmails } from './emailReader.js';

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
      const emails = await fetchNewEmails(account, config.maxEmailsPerPoll);

      if (emails.length === 0) {
        console.log(`   ✉️  ${account.label}: No new emails.`);
        continue;
      }

      console.log(`   ✉️  ${account.label}: ${emails.length} new email(s) found.`);

      for (const email of emails) {
        const text = formatEmail(account, email);
        await sendMessage(config.myNumber, text);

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
  console.log(`To number : ${config.myNumber}\n`);

  // Connect to WhatsApp (this will show the QR code if not yet linked)
  await connectWhatsApp();

  // Wait a few seconds for connection to fully open before first poll
  await new Promise(r => setTimeout(r, 6000));

  // Run immediately, then repeat on interval
  await pollAllAccounts();
  setInterval(pollAllAccounts, config.pollIntervalMs);
}

main().catch(err => {
  console.error('Fatal error:', err);
  process.exit(1);
});
