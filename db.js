// ============================================================
//  db.js  —  Lightweight JSON state store (tracks last-seen UIDs)
// ============================================================
import fs from 'node:fs';

const STATE_FILE = 'state.json';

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
