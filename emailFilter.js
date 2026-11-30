// ============================================================
//  emailFilter.js  —  Smart email filtering engine
// ============================================================

export const DEFAULT_FILTERS = Object.freeze({
  enabled: true,
  filterPromotions: true,
  filterNewsletters: false,
  filterSocial: false,
  filterNoReply: false,
  blockedSenders: '',
  blockedSubjects: '',
  vipSenders: '',
  vipKeywords: '',
});

const SOCIAL_DOMAINS = [
  'facebookmail.com',
  'linkedin.com',
  'x.com',
  'twitter.com',
  'instagram.com',
  'tiktok.com',
  'redditmail.com',
  'pinterest.com',
  'discord.com',
  'youtube.com',
];

const NO_REPLY_TOKENS = [
  'noreply',
  'no-reply',
  'donotreply',
  'do-not-reply',
];

const PROMO_CUE_PATTERNS = [
  /%\s*off\b/i,
  /\bpromo/i,
  /\bdiscount/i,
  /\bsale\b/i,
  /\bblack\s+friday\b/i,
  /\boferta/i,
  /\bdesconto/i,
  /\bcupo(?:m|ns)\b/i,
  /\bfrete\s+gr[aá]tis\b/i,
  /\bunsubscribe\b/i,
  /\bopt[- ]out\b/i,
  /\bshop\s+now\b/i,
  /\blimited\s+time\b/i,
];

const NEWSLETTER_CUE_PATTERNS = [
  /\bnewsletter/i,
  /\bdigest\b/i,
  /\bweekly\s+roundup\b/i,
  /\bview\s+in\s+(?:your\s+)?browser\b/i,
];

const ESP_PROMO_HEADER_PREFIXES = [
  'x-mailgun-',
  'x-sendgrid-',
  'x-ses-',
];

/**
 * Extracts a normalized lowercase email address from a From header string or mailparser `from` object.
 * @param {string|object|null|undefined} fromText
 * @returns {string}
 */
export function extractEmailAddress(fromText) {
  if (!fromText) return '';

  if (typeof fromText === 'object') {
    const firstAddr = fromText.value?.[0]?.address;
    if (typeof firstAddr === 'string' && firstAddr.includes('@')) {
      return firstAddr.trim().toLowerCase();
    }
    if (typeof fromText.text === 'string') {
      return extractEmailAddress(fromText.text);
    }
    return '';
  }

  const str = String(fromText).trim();
  if (!str) return '';

  const bracketMatch = str.match(/<([^<>\s]+@[^<>\s]+)>/);
  if (bracketMatch) {
    return bracketMatch[1].trim().toLowerCase();
  }

  const plainMatch = str.match(/[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}/);
  if (plainMatch) {
    return plainMatch[0].trim().toLowerCase();
  }

  const fallbackMatch = str.match(/[^\s<>"',;()]+@[^\s<>"',;()]+/);
  return fallbackMatch ? fallbackMatch[0].trim().toLowerCase() : '';
}

/**
 * Splits a comma/newline-separated string into trimmed, lowercased, non-empty entries.
 */
function parseRuleList(value) {
  if (!value) return [];
  if (Array.isArray(value)) {
    return value.map(item => String(item ?? '').trim().toLowerCase()).filter(Boolean);
  }
  return String(value)
    .split(/[,\r\n]+/)
    .map(item => item.trim().toLowerCase())
    .filter(Boolean);
}

/**
 * Converts a header value (string, array, or mailparser structured header) to a lowercase string.
 */
function headerValueToString(val) {
  if (val == null) return '';
  if (typeof val === 'string') return val.toLowerCase();
  if (Array.isArray(val)) return val.map(headerValueToString).filter(Boolean).join(' ');
  if (typeof val === 'object') {
    if (typeof val.text === 'string') return val.text.toLowerCase();
    if (typeof val.value === 'string') return val.value.toLowerCase();
    if (Array.isArray(val.value)) return headerValueToString(val.value);
  }
  return String(val).toLowerCase();
}

/**
 * Normalizes mailparser `headers` (Map) or plain object into a lowercase Map<string, string>.
 */
function normalizeHeaders(headers) {
  const map = new Map();
  if (!headers) return map;

  const entries = headers instanceof Map
    ? headers.entries()
    : Array.isArray(headers)
      ? headers
      : typeof headers === 'object'
        ? Object.entries(headers)
        : [];

  for (const [k, v] of entries) {
    const key = String(k ?? '').trim().toLowerCase();
    if (!key) continue;
    const valStr = headerValueToString(v).trim();
    if (map.has(key)) {
      map.set(key, `${map.get(key)} ${valStr}`.trim());
    } else {
      map.set(key, valStr);
    }
  }
  return map;
}

function stripHtmlBasic(html) {
  return String(html || '')
    .replace(/<style[\s\S]*?<\/style>/gi, ' ')
    .replace(/<[^>]+>/g, ' ')
    .replace(/\s+/g, ' ')
    .trim();
}

/**
 * Checks whether any rule in `patterns` matches the sender address or From display text.
 */
function matchesSenderList(patterns, senderEmail, fromTextLower) {
  for (const pattern of patterns) {
    if (pattern.startsWith('@')) {
      if (senderEmail) {
        if (senderEmail.endsWith(pattern)) return true;
      } else if (fromTextLower.includes(pattern)) {
        return true;
      }
      continue;
    }

    if (
      (senderEmail && (senderEmail === pattern || senderEmail.includes(pattern))) ||
      (fromTextLower && fromTextLower.includes(pattern))
    ) {
      return true;
    }
  }
  return false;
}

function matchesAnyKeyword(patterns, ...fields) {
  for (const pattern of patterns) {
    for (const field of fields) {
      if (field && field.includes(pattern)) return true;
    }
  }
  return false;
}

function matchesAnyPattern(patterns, text) {
  if (!text) return false;
  return patterns.some(re => re.test(text));
}

function hasHeaderWithPrefix(headersMap, prefixes) {
  for (const [key, val] of headersMap.entries()) {
    if (!val) continue;
    if (prefixes.some(prefix => key.startsWith(prefix))) {
      return true;
    }
  }
  return false;
}

function isPromotionEmail(headersMap, combinedText) {
  const gmLabels = headersMap.get('x-gm-labels') || '';
  if (gmLabels.includes('promo')) {
    return true;
  }

  const precedence = headersMap.get('precedence') || '';
  if (/\b(?:bulk|junk)\b/i.test(precedence)) {
    return true;
  }

  const campaignId = headersMap.get('x-campaign-id') || '';
  if (campaignId.length > 0) {
    return true;
  }

  if (matchesAnyPattern(PROMO_CUE_PATTERNS, combinedText)) {
    return true;
  }

  const hasBulkEspHeader =
    Boolean(headersMap.get('feedback-id')) ||
    hasHeaderWithPrefix(headersMap, ESP_PROMO_HEADER_PREFIXES);

  return (
    hasBulkEspHeader &&
    Boolean(headersMap.get('list-unsubscribe')) &&
    !headersMap.get('list-id')
  );
}

function isNewsletterEmail(headersMap, combinedText) {
  if (headersMap.get('list-unsubscribe') || headersMap.get('list-id')) {
    return true;
  }

  const precedence = headersMap.get('precedence') || '';
  if (/\blist\b/i.test(precedence)) {
    return true;
  }

  return matchesAnyPattern(NEWSLETTER_CUE_PATTERNS, combinedText);
}

function isSocialEmail(senderEmail, fromTextLower) {
  const domain = senderEmail.includes('@') ? senderEmail.split('@')[1] : '';
  if (domain) {
    return SOCIAL_DOMAINS.some(
      social => domain === social || domain.endsWith(`.${social}`)
    );
  }

  return SOCIAL_DOMAINS.some(
    social => fromTextLower.includes(`@${social}`) || fromTextLower.includes(`.${social}`)
  );
}

function isNoReplyEmail(senderEmail, fromTextLower) {
  const target = senderEmail || fromTextLower;
  if (!target) return false;
  return NO_REPLY_TOKENS.some(token => target.includes(token));
}

/**
 * Evaluates a parsed email against the active filter configuration.
 * @param {object} parsedEmail - mailparser result or `{ from, subject, snippet, text, headers }`
 * @param {object} [filterConfig] - filter settings matching DEFAULT_FILTERS shape
 * @returns {{ pass: boolean, reason: string }}
 */
export function evaluateEmail(parsedEmail, filterConfig) {
  const cfg = { ...DEFAULT_FILTERS, ...(filterConfig || {}) };
  if (cfg.enabled === false) {
    return { pass: true, reason: '' };
  }

  const fromText = typeof parsedEmail?.from === 'string'
    ? parsedEmail.from
    : parsedEmail?.from?.text || '';
  const fromTextLower = fromText.trim().toLowerCase();

  const senderEmail = (
    (typeof parsedEmail?.senderEmail === 'string' ? parsedEmail.senderEmail.trim().toLowerCase() : '') ||
    extractEmailAddress(parsedEmail?.from) ||
    extractEmailAddress(fromText)
  );

  const subject = String(parsedEmail?.subject || '');
  const subjectLower = subject.toLowerCase();

  const rawBodyText =
    parsedEmail?.text ||
    parsedEmail?.snippet ||
    (parsedEmail?.html ? stripHtmlBasic(parsedEmail.html) : '');
  const bodySnippetLower = String(rawBodyText || '').slice(0, 1000).toLowerCase();
  const combinedText = `${subject}\n${rawBodyText || ''}`;

  // 1. VIP overrides first (always pass)
  const vipSenders = parseRuleList(cfg.vipSenders);
  if (vipSenders.length > 0 && matchesSenderList(vipSenders, senderEmail, fromTextLower)) {
    return { pass: true, reason: 'VIP override' };
  }

  const vipKeywords = parseRuleList(cfg.vipKeywords);
  if (vipKeywords.length > 0 && matchesAnyKeyword(vipKeywords, subjectLower, bodySnippetLower)) {
    return { pass: true, reason: 'VIP override' };
  }

  // 2. Explicit block rules
  const blockedSenders = parseRuleList(cfg.blockedSenders);
  if (blockedSenders.length > 0 && matchesSenderList(blockedSenders, senderEmail, fromTextLower)) {
    return { pass: false, reason: 'Blocked sender' };
  }

  const blockedSubjects = parseRuleList(cfg.blockedSubjects);
  if (blockedSubjects.length > 0 && matchesAnyKeyword(blockedSubjects, subjectLower)) {
    return { pass: false, reason: 'Blocked subject keyword' };
  }

  // 3. Smart preset filters
  const headersMap = normalizeHeaders(parsedEmail?.headers);

  if (cfg.filterPromotions && isPromotionEmail(headersMap, combinedText)) {
    return { pass: false, reason: 'Promotions / Marketing' };
  }

  if (cfg.filterNewsletters && isNewsletterEmail(headersMap, combinedText)) {
    return { pass: false, reason: 'Newsletter / Bulk' };
  }

  if (cfg.filterSocial && isSocialEmail(senderEmail, fromTextLower)) {
    return { pass: false, reason: 'Social notification' };
  }

  if (cfg.filterNoReply && isNoReplyEmail(senderEmail, fromTextLower)) {
    return { pass: false, reason: 'No-reply sender' };
  }

  return { pass: true, reason: '' };
}
