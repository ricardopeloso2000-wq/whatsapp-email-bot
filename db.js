// ============================================================
//  db.js  —  Lightweight JSON state store (tracks last-seen UIDs)
// ============================================================
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const PROJECT_ROOT = path.dirname(fileURLToPath(import.meta.url));
const DATA_DIR = process.env.APP_DATA_DIR ? path.resolve(process.env.APP_DATA_DIR) : PROJECT_ROOT;
const STATE_FILE = path.join(DATA_DIR, 'state.json');

function readState() {
  try {
    if (!fs.existsSync(STATE_FILE)) return {};
    return JSON.parse(fs.readFileSync(STATE_FILE, 'utf8'));
  } catch {
    return {};
  }
}

function writeState(state) {
  fs.writeFileSync(STATE_FILE, JSON.stringify(state, null, 2), 'utf8');
}

/** Returns the last-seen UID for an email account (0 if never seen). */
export function getLastUid(email) {
  const state = readState();
  return state[email] || 0;
}

/** Saves the latest UID for an email account. */
export function setLastUid(email, uid) {
  const state = readState();
  state[email] = uid;
  writeState(state);
}

/** Clears all tracked UIDs so unread emails can be re-evaluated. */
export function resetAllUids() {
  writeState({});
}
