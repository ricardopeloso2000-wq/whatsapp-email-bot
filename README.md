# 📬 WhatsApp Email Bot

A Windows desktop app and Node.js bot that polls multiple email accounts via IMAP and forwards new unread emails to your WhatsApp using [Baileys](https://github.com/WhiskeySockets/Baileys).

## Features

- **Desktop UI & System Tray (`WhatsAppEmailBot.exe`)** — Start/stop the bot, scan the WhatsApp QR code inside the window, view forwarded emails and live logs, manage accounts, and minimize to the Windows System Tray.
- **Run in Background & Auto-Start** — Closing the window keeps the bot running in the tray; optional Windows startup (`--minimized`) auto-starts it on sign-in.
- **Multiple email accounts** — Configure Gmail, Outlook, Yahoo, iCloud, or custom IMAP servers directly in the UI or via `.env`.
- **Dedicated WhatsApp Group support** — Forward emails into a specific WhatsApp group (or load your groups in Settings) instead of messaging yourself.
- **Duplicate protection** — Tracks the last-seen email `UID` per account locally (`state.json`) without marking emails as read.

## Project Structure

| File / Folder | Purpose |
| --- | --- |
| `WhatsAppEmailBot.exe` | Windows Desktop UI + System Tray executable (built from `desktop-app/`) |
| `desktop-app/` | .NET 9 WinForms UI source (`Program.cs`, `MainForm.cs`, `AccountDialog.cs`, `NodeBridge.cs`, `Models.cs`) |
| `guiBridge.js` | JSON-lines `stdin`/`stdout` IPC controller connecting the desktop UI to the Node bot |
| `index.js` | CLI entry point (`npm start`) |
| `configStore.js` & `config.js` | Dynamic `.env` reader/writer and CLI validator |
| `emailReader.js` | Connects via IMAP, fetches `UNSEEN` emails, and extracts text snippets |
| `whatsapp.js` | Manages the Baileys WhatsApp session, QR code generation, groups, and message sending |
| `db.js` | Local JSON store (`state.json`) tracking the last-seen `UID` per account |
| `scripts/generate-icon.js` | Generates `desktop-app/app.ico` |
| `.env.example` | Environment variable template |

---

## Prerequisites

- **Node.js v20+** (LTS recommended): download from [nodejs.org](https://nodejs.org)
- **.NET 9 Desktop Runtime / SDK** (Windows): already included if you built from source; required to run `WhatsAppEmailBot.exe`
- **WhatsApp** on your phone
- **Gmail App Passwords** for each Gmail account you want to monitor

---

## Option A: Desktop App (`WhatsAppEmailBot.exe`) — Recommended

1. **Install Node dependencies** (one time):
   ```powershell
   npm install
   ```
2. **Build the executable** (if `WhatsAppEmailBot.exe` is not already in the folder):
   ```powershell
   npm run build:exe
   ```
3. **Double-click `WhatsAppEmailBot.exe`** (or run `npm run gui`).
4. **Configure inside the UI**:
   - Open the **Email Accounts** tab → **Add Account** (enter your Gmail address and 16-character App Password).
   - Open **Settings & Background** → enter your WhatsApp number (and optionally **Load My Groups** after connecting to pick a dedicated group).
   - Optionally check **Keep running in System Tray when closing window (X)**, **Run automatically in background when Windows starts**, or click **Create Desktop Shortcut**.
5. Click **▶ Start Bot** in the top bar. If this is your first run, a QR code appears in the **Dashboard** tab — scan it with **WhatsApp → Linked Devices → Link a Device**.

---

## Option B: Command-Line Mode (`npm start`)

### 1. Generate Gmail App Passwords

Gmail requires an **App Password** (16 characters) instead of your regular Google password when connecting via IMAP:

1. Open your Google Account → **Security**.
2. Make sure **2-Step Verification** is enabled.
3. Search for **App Passwords**, create one (e.g., named `EmailBot`), and copy the 16-character password.
4. Repeat for each Gmail account you want to add.

### 2. Configure `.env`

Copy `.env.example` to `.env`:

```powershell
Copy-Item .env.example .env
```

Edit `.env` and fill in your values:

```env
# Your WhatsApp number (country code + number, no + or spaces)
WHATSAPP_MY_NUMBER=5511999998888

# Optional: Send to a dedicated WhatsApp Group instead of your personal chat
# WHATSAPP_GROUP_NAME=My Emails

# Account 1
ACCOUNT_1_LABEL=Personal Gmail
ACCOUNT_1_EMAIL=you@gmail.com
ACCOUNT_1_PASSWORD=abcd efgh ijkl mnop

# Account 2
ACCOUNT_2_LABEL=Work Gmail
ACCOUNT_2_EMAIL=work@gmail.com
ACCOUNT_2_PASSWORD=xxxx xxxx xxxx xxxx

# Polling interval in milliseconds (120000 = 2 minutes)
POLL_INTERVAL_MS=120000

# Maximum emails forwarded per poll cycle per account
MAX_EMAILS_PER_POLL=5
```

> **Adding more accounts:** Add `ACCOUNT_3_LABEL`, `ACCOUNT_3_EMAIL`, `ACCOUNT_3_PASSWORD`, and so on (plus optional `ACCOUNT_N_HOST` and `ACCOUNT_N_PORT` for non-Gmail providers).

### 3. Run the CLI bot

```powershell
npm start
```

*(Or `npm run dev` to auto-restart on file changes.)*

### Example Message

```text
📧 *[Work Gmail]*
👤 *From:* Alice <alice@company.com>
📌 *Subject:* Q4 Report — please review
🕐 *Date:* 30/11/2026, 10:45:00

_Hi, please find the Q4 report attached for your review..._
```

---

## Troubleshooting

| Issue | Fix |
| --- | --- |
| `No email accounts found in .env` | Add an account in the **Email Accounts** tab or configure `.env`. |
| Gmail authentication error | Confirm 2-Step Verification is enabled and you are using a 16-character App Password. |
| QR code expired | Click **Stop Bot** and **Start Bot** again (or restart `npm start`) to generate a fresh QR code. |
| `Logged out from WhatsApp` | Click **Unlink / Change WhatsApp Phone** in Settings (or delete `auth_info_baileys/`) and re-link. |
| Duplicate or missed emails | Click **Reset Seen-Emails History** in Settings (or delete `state.json`). |

---

## Security Notes

- `.gitignore` excludes `.env`, `auth_info_baileys/`, `state.json`, `ui-prefs.json`, `WhatsAppEmailBot.exe`, `node_modules/`, and `.NET` build folders (`desktop-app/bin/`, `desktop-app/obj/`). Never commit `.env` or `auth_info_baileys/`.
- **Note on WhatsApp ToS:** Baileys uses the unofficial WhatsApp Web protocol. Keep `MAX_EMAILS_PER_POLL` reasonable and avoid high-volume messaging to reduce the risk of account restrictions.
