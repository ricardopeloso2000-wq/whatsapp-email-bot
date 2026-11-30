// ============================================================
//  configStore.js  —  Dynamic .env reader and writer
// ============================================================
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import dotenv from 'dotenv';
import { DEFAULT_FILTERS } from './emailFilter.js';

export const PROJECT_ROOT = path.dirname(fileURLToPath(import.meta.url));
export const DATA_DIR = process.env.APP_DATA_DIR ? path.resolve(process.env.APP_DATA_DIR) : PROJECT_ROOT;
export const DEFAULT_ENV_PATH = path.join(DATA_DIR, '.env');

function parseBoolEnv(rawVal, defaultVal) {
  if (rawVal === undefined || rawVal === '') return defaultVal;
  const normalized = String(rawVal).trim().toLowerCase();
  if (normalized === 'true' || normalized === '1' || normalized === 'yes') return true;
  if (normalized === 'false' || normalized === '0' || normalized === 'no') return false;
  return defaultVal;
}

/**
 * Formats a value for safe .env serialization.
 */
function formatEnvVal(value) {
  const str = String(value ?? '');
  if (
    str.length === 0 ||
    /[#"\r\n]/.test(str) ||
    /^\s|\s$/.test(str)
  ) {
    const escaped = str
      .replace(/\\/g, '\\\\')
      .replace(/"/g, '\\"')
      .replace(/\r/g, '\\r')
      .replace(/\n/g, '\\n');
    return `"${escaped}"`;
  }
  return str;
}

/**
 * Parses .env from disk without throwing if missing or unconfigured.
 */
export function loadConfig(envPath = DEFAULT_ENV_PATH) {
  let raw = {};
  if (fs.existsSync(envPath)) {
    const content = fs.readFileSync(envPath, 'utf8');
    raw = dotenv.parse(content);
  }

  const accounts = [];
  let n = 1;
  while (raw[`ACCOUNT_${n}_EMAIL`] !== undefined) {
    const email = (raw[`ACCOUNT_${n}_EMAIL`] || '').trim();
    if (email.length > 0) {
      accounts.push({
        label: (raw[`ACCOUNT_${n}_LABEL`] || `Account ${n}`).trim(),
        email,
        password: raw[`ACCOUNT_${n}_PASSWORD`] || '',
        host: (raw[`ACCOUNT_${n}_HOST`] || 'imap.gmail.com').trim() || 'imap.gmail.com',
        port: parseInt(raw[`ACCOUNT_${n}_PORT`] || '993', 10) || 993,
        tls: raw[`ACCOUNT_${n}_TLS`] !== 'false',
      });
    }
    n++;
  }

  const pollIntervalMs = Math.max(
    15000,
    parseInt(raw.POLL_INTERVAL_MS || '120000', 10) || 120000
  );
  const maxEmailsPerPoll = Math.max(
    1,
    parseInt(raw.MAX_EMAILS_PER_POLL || '5', 10) || 5
  );

  const filters = {
    enabled: parseBoolEnv(raw.FILTER_ENABLED, DEFAULT_FILTERS.enabled),
    filterPromotions: parseBoolEnv(raw.FILTER_PROMOTIONS, DEFAULT_FILTERS.filterPromotions),
    filterNewsletters: parseBoolEnv(raw.FILTER_NEWSLETTERS, DEFAULT_FILTERS.filterNewsletters),
    filterSocial: parseBoolEnv(raw.FILTER_SOCIAL, DEFAULT_FILTERS.filterSocial),
    filterNoReply: parseBoolEnv(raw.FILTER_NOREPLY, DEFAULT_FILTERS.filterNoReply),
    blockedSenders: (raw.FILTER_BLOCKED_SENDERS || '').trim(),
    blockedSubjects: (raw.FILTER_BLOCKED_SUBJECTS || '').trim(),
    vipSenders: (raw.FILTER_VIP_SENDERS || '').trim(),
    vipKeywords: (raw.FILTER_VIP_KEYWORDS || '').trim(),
  };

  return {
    myNumber: (raw.WHATSAPP_MY_NUMBER || '').trim(),
    groupName: (raw.WHATSAPP_GROUP_NAME || '').trim(),
    pollIntervalMs,
    maxEmailsPerPoll,
    accounts,
    filters,
  };
}

/**
 * Persists config object cleanly back to .env.
 */
export function saveConfig(cfg, envPath = DEFAULT_ENV_PATH) {
  const myNumber = (cfg?.myNumber || '').trim();
  const groupName = (cfg?.groupName || '').trim();
  const pollIntervalMs = Math.max(15000, parseInt(cfg?.pollIntervalMs || 120000, 10) || 120000);
  const maxEmailsPerPoll = Math.max(1, parseInt(cfg?.maxEmailsPerPoll || 5, 10) || 5);
  const accounts = Array.isArray(cfg?.accounts) ? cfg.accounts : [];
  const rawFilters = cfg?.filters || {};
  const filters = {
    enabled: rawFilters.enabled !== undefined ? Boolean(rawFilters.enabled) : DEFAULT_FILTERS.enabled,
    filterPromotions: rawFilters.filterPromotions !== undefined ? Boolean(rawFilters.filterPromotions) : DEFAULT_FILTERS.filterPromotions,
    filterNewsletters: rawFilters.filterNewsletters !== undefined ? Boolean(rawFilters.filterNewsletters) : DEFAULT_FILTERS.filterNewsletters,
    filterSocial: rawFilters.filterSocial !== undefined ? Boolean(rawFilters.filterSocial) : DEFAULT_FILTERS.filterSocial,
    filterNoReply: rawFilters.filterNoReply !== undefined ? Boolean(rawFilters.filterNoReply) : DEFAULT_FILTERS.filterNoReply,
    blockedSenders: String(rawFilters.blockedSenders ?? '').trim(),
    blockedSubjects: String(rawFilters.blockedSubjects ?? '').trim(),
    vipSenders: String(rawFilters.vipSenders ?? '').trim(),
    vipKeywords: String(rawFilters.vipKeywords ?? '').trim(),
  };

  const lines = [
    '# ============================================================',
    '#  WhatsApp Email Bot — Environment Variables',
    '#  Managed by WhatsAppEmailBot / .env',
    '# ============================================================',
    '',
    '# --- WhatsApp Delivery ---',
    `WHATSAPP_MY_NUMBER=${formatEnvVal(myNumber)}`,
    groupName
      ? `WHATSAPP_GROUP_NAME=${formatEnvVal(groupName)}`
      : '# WHATSAPP_GROUP_NAME=',
    '',
    '# --- Email Accounts ---',
  ];

  accounts.forEach((acc, idx) => {
    const num = idx + 1;
    const host = (acc.host || 'imap.gmail.com').trim() || 'imap.gmail.com';
    const port = parseInt(acc.port || 993, 10) || 993;
    const tls = acc.tls !== false;

    lines.push('');
    lines.push(`# Account ${num}`);
    lines.push(`ACCOUNT_${num}_LABEL=${formatEnvVal((acc.label || `Account ${num}`).trim())}`);
    lines.push(`ACCOUNT_${num}_EMAIL=${formatEnvVal((acc.email || '').trim())}`);
    lines.push(`ACCOUNT_${num}_PASSWORD=${formatEnvVal(acc.password || '')}`);
    if (host !== 'imap.gmail.com' || port !== 993) {
      lines.push(`ACCOUNT_${num}_HOST=${formatEnvVal(host)}`);
      lines.push(`ACCOUNT_${num}_PORT=${port}`);
    }
    if (!tls) {
      lines.push(`ACCOUNT_${num}_TLS=false`);
    }
  });

  lines.push('');
  lines.push('# --- Polling Settings ---');
  lines.push(`POLL_INTERVAL_MS=${pollIntervalMs}`);
  lines.push(`MAX_EMAILS_PER_POLL=${maxEmailsPerPoll}`);
  lines.push('');
  lines.push('# --- Smart Email Filtering ---');
  lines.push(`FILTER_ENABLED=${filters.enabled}`);
  lines.push(`FILTER_PROMOTIONS=${filters.filterPromotions}`);
  lines.push(`FILTER_NEWSLETTERS=${filters.filterNewsletters}`);
  lines.push(`FILTER_SOCIAL=${filters.filterSocial}`);
  lines.push(`FILTER_NOREPLY=${filters.filterNoReply}`);
  lines.push(`FILTER_BLOCKED_SENDERS=${formatEnvVal(filters.blockedSenders)}`);
  lines.push(`FILTER_BLOCKED_SUBJECTS=${formatEnvVal(filters.blockedSubjects)}`);
  lines.push(`FILTER_VIP_SENDERS=${formatEnvVal(filters.vipSenders)}`);
  lines.push(`FILTER_VIP_KEYWORDS=${formatEnvVal(filters.vipKeywords)}`);
  lines.push('');

  fs.writeFileSync(envPath, lines.join('\n'), 'utf8');
}
