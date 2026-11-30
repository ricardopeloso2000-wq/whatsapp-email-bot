# 📬 WhatsApp Email Bot

A Node.js bot that polls multiple Gmail accounts via IMAP and forwards new unread emails to your WhatsApp using [Baileys](https://github.com/WhiskeySockets/Baileys).

## Features

- **Multiple email accounts** configured via `.env` (`ACCOUNT_1_*`, `ACCOUNT_2_*`, etc.)
- **No Meta Business API required** — connects via WhatsApp Web QR code
- **Duplicate protection** — tracks the last-seen email `UID` per account locally (`state.json`)
- **Clean previews** — sends sender, subject, timestamp, and a 300-character plain-text snippet without marking emails as read

## Project Structure

| File | Purpose |
| --- | --- |
| `index.js` | Main loop: connects WhatsApp and polls accounts on an interval |
| `config.js` | Loads and validates settings and `ACCOUNT_N_*` entries from `.env` |
| `emailReader.js` | Connects via IMAP, fetches `UNSEEN` emails, and extracts text snippets |
| `whatsapp.js` | Manages the Baileys WhatsApp session, QR code login, and message sending |
| `db.js` | Local JSON store (`state.json`) tracking the last-seen `UID` per account |
| `.env.example` | Environment variable template |

---

## Prerequisites

- **Node.js v20+** (LTS recommended): download from [nodejs.org](https://nodejs.org)
- **WhatsApp** on your phone
- **Gmail App Passwords** for each Gmail account you want to monitor

---

## Setup

### 1. Clone the repository & install dependencies

```powershell
git clone https://github.com/ricardopeloso2000-wq/whatsapp-email-bot.git
cd whatsapp-email-bot
npm install
```

### 2. Generate Gmail App Passwords

Gmail requires an **App Password** (16 characters) instead of your regular Google password when connecting via IMAP:

1. Open your Google Account → **Security**.
2. Make sure **2-Step Verification** is enabled.
3. Search for **App Passwords**, create one (e.g., named `EmailBot`), and copy the 16-character password.
4. Repeat for each Gmail account you want to add.

### 3. Configure `.env`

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

> **Adding more accounts:** Just add `ACCOUNT_3_LABEL`, `ACCOUNT_3_EMAIL`, `ACCOUNT_3_PASSWORD`, and so on. `config.js` loads them automatically in order.
>
> **Other IMAP providers:** By default `config.js` uses `imap.gmail.com` on port `993` with TLS. To use Outlook, Yahoo, or a custom domain, update `host` in `config.js`.

---

## Running the Bot

Start the bot:

```powershell
npm start
```

*(Or `npm run dev` to auto-restart on file changes.)*

### First-Time WhatsApp Link

1. On first run, a **QR code** is printed in the terminal.
2. Open **WhatsApp** on your phone → **Settings / ⋮** → **Linked Devices** → **Link a Device**.
3. Scan the QR code.
4. Once connected, the terminal prints `✅ WhatsApp connected!` and begins checking your inboxes immediately.

Your WhatsApp session is saved in `auth_info_baileys/`, so you won't need to scan the QR code again on future restarts.

### Example Message

```text
📧 *[Work Gmail]*
👤 *From:* Alice <alice@company.com>
📌 *Subject:* Q4 Report — please review
🕐 *Date:* 30/11/2026, 10:45:00

_Hi, please find the Q4 report attached for your review..._
```

---

## Running in the Background (24/7)

To keep the bot running after closing your terminal, use **PM2**:

```powershell
npm install -g pm2
pm2 start index.js --name email-bot
pm2 logs email-bot
```

---

## Troubleshooting

| Issue | Fix |
| --- | --- |
| `No email accounts found in .env` | Ensure `.env` exists and `ACCOUNT_1_EMAIL` / `ACCOUNT_1_PASSWORD` are set. |
| Gmail authentication error | Confirm 2-Step Verification is enabled and you are using a 16-character App Password. |
| QR code expired | Stop the bot (`Ctrl+C`) and run `npm start` again to generate a fresh QR code. |
| `Logged out from WhatsApp` | Delete the `auth_info_baileys/` folder and restart to re-link your phone. |
| Duplicate or missed emails | Delete `state.json` to reset the last-seen email `UID` tracker. |

---

## Security Notes

- `.gitignore` excludes `.env`, `auth_info_baileys/`, `state.json`, and `node_modules/`. Never commit these files.
- **Note on WhatsApp ToS:** Baileys uses the unofficial WhatsApp Web protocol. Keep `MAX_EMAILS_PER_POLL` reasonable and avoid high-volume messaging to reduce the risk of account restrictions.
