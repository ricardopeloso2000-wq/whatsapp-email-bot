// ============================================================
//  config.js  —  Loads and validates environment variables
// ============================================================
import 'dotenv/config';

/**
 * Parse all ACCOUNT_N_* variables from .env into an array of objects.
 * Example: ACCOUNT_1_LABEL, ACCOUNT_1_EMAIL, ACCOUNT_1_PASSWORD → account[0]
 */
function loadAccounts() {
  const accounts = [];
  let n = 1;
  while (process.env[`ACCOUNT_${n}_EMAIL`]) {
    accounts.push({
      label: process.env[`ACCOUNT_${n}_LABEL`] || `Account ${n}`,
      email: process.env[`ACCOUNT_${n}_EMAIL`],
      password: process.env[`ACCOUNT_${n}_PASSWORD`],
      host: 'imap.gmail.com',   // change per-account if needed
      port: 993,
      tls: true,
    });
    n++;
  }
  if (accounts.length === 0) {
    throw new Error('No email accounts found in .env — add ACCOUNT_1_EMAIL, ACCOUNT_1_PASSWORD, etc.');
  }
  return accounts;
}

export const config = {
  myNumber: process.env.WHATSAPP_MY_NUMBER,   // e.g. "5511999998888"
  groupName: process.env.WHATSAPP_GROUP_NAME?.trim() || '',
  accounts: loadAccounts(),
  pollIntervalMs: parseInt(process.env.POLL_INTERVAL_MS || '120000', 10),
  maxEmailsPerPoll: parseInt(process.env.MAX_EMAILS_PER_POLL || '5', 10),
};
