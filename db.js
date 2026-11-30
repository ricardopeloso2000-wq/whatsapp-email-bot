// ============================================================
//  db.js  —  Tiny SQLite state store (tracks last-seen UIDs)
// ============================================================
import Database from 'better-sqlite3';

const db = new Database('state.db');

// Create the table if it doesn't exist yet
db.exec(`
  CREATE TABLE IF NOT EXISTS last_uid (
    email TEXT PRIMARY KEY,
    uid   INTEGER NOT NULL DEFAULT 0
  )
`);

const getStmt = db.prepare('SELECT uid FROM last_uid WHERE email = ?');
const upsertStmt = db.prepare(`
  INSERT INTO last_uid (email, uid) VALUES (?, ?)
  ON CONFLICT(email) DO UPDATE SET uid = excluded.uid
`);

/** Returns the last-seen UID for an email account (0 if never seen). */
export function getLastUid(email) {
  const row = getStmt.get(email);
  return row ? row.uid : 0;
}

/** Saves the latest UID for an email account. */
export function setLastUid(email, uid) {
  upsertStmt.run(email, uid);
}
