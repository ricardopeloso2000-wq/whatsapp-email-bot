// ============================================================
//  config.js  —  Loads and validates environment variables for CLI
// ============================================================
import { loadConfig } from './configStore.js';

const loaded = loadConfig();

if (loaded.accounts.length === 0) {
  throw new Error('No email accounts found in .env — add ACCOUNT_1_EMAIL, ACCOUNT_1_PASSWORD, etc.');
}

export const config = loaded;
