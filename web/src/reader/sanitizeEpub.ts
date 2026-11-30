import type { FoliateBook, FoliateDataTransformDetail } from 'foliate-js/view.js';

const BLOCKED_TAGS = new Set([
  'script',
  'iframe',
  'object',
  'embed',
  'applet',
  'base',
  'form',
  'frame',
  'frameset',
]);

const URL_ATTRS = new Set(['href', 'src', 'xlink:href', 'action', 'formaction', 'poster', 'data']);

const MARKUP_MIME_TYPES = new Set([
  'application/xhtml+xml',
  'text/html',
  'image/svg+xml',
  'application/xml',
  'text/xml',
]);

function isDangerousUri(rawValue: string): boolean {
  let normalized = '';
  for (const ch of rawValue) {
    const code = ch.charCodeAt(0);
    if (code > 0x20 && code !== 0x7f) {
      normalized += ch.toLowerCase();
    }
  }
  return (
    normalized.startsWith('javascript:') ||
    normalized.startsWith('vbscript:') ||
    normalized.startsWith('data:text/html') ||
    normalized.startsWith('data:application/xhtml') ||
    normalized.startsWith('data:image/svg+xml')
  );
}

export function isSafeExternalHref(rawHref: string | undefined): boolean {
  if (!rawHref) {
    return false;
  }
  try {
    const parsed = new URL(rawHref);
    return parsed.protocol === 'https:' || parsed.protocol === 'http:';
  } catch {
    return false;
  }
}

function sanitizeDomTree(doc: Document): void {
  const all = Array.from(doc.getElementsByTagName('*'));
  for (const el of all) {
    const tag = el.localName.toLowerCase();
    if (BLOCKED_TAGS.has(tag)) {
      el.remove();
      continue;
    }

    if (tag === 'meta') {
      const httpEquiv = el.getAttribute('http-equiv')?.trim().toLowerCase();
      if (httpEquiv === 'refresh' || httpEquiv === 'set-cookie') {
        el.remove();
        continue;
      }
    }

    if (tag === 'link') {
      const rel = el.getAttribute('rel')?.trim().toLowerCase() ?? '';
      const asAttr = el.getAttribute('as')?.trim().toLowerCase() ?? '';
      if (rel.includes('modulepreload') || (rel.includes('preload') && asAttr === 'script')) {
        el.remove();
        continue;
      }
    }

    for (const attr of Array.from(el.attributes)) {
      const name = attr.name.toLowerCase();
      if (name.startsWith('on') || name === 'srcdoc') {
        el.removeAttribute(attr.name);
        continue;
      }
      if (URL_ATTRS.has(name) && isDangerousUri(attr.value)) {
        el.removeAttribute(attr.name);
      }
    }
  }
}

export function sanitizeEpubMarkup(markup: string, mimeType: string): string {
  const lowerMime = mimeType.split(';')[0]?.trim().toLowerCase() ?? '';
  if (!MARKUP_MIME_TYPES.has(lowerMime)) {
    return markup;
  }

  const parser = new DOMParser();
  const parseType: DOMParserSupportedType =
    lowerMime === 'text/html'
      ? 'text/html'
      : lowerMime === 'image/svg+xml'
        ? 'image/svg+xml'
        : 'application/xhtml+xml';

  let doc = parser.parseFromString(markup, parseType);
  const parseError = doc.getElementsByTagName('parsererror').length > 0;
  if (parseError && parseType !== 'text/html') {
    doc = parser.parseFromString(markup, 'text/html');
    sanitizeDomTree(doc);
    return new XMLSerializer().serializeToString(doc);
  }

  sanitizeDomTree(doc);
  return new XMLSerializer().serializeToString(doc);
}

function isTransformEvent(event: Event): event is CustomEvent<FoliateDataTransformDetail> {
  return 'detail' in event && typeof event.detail === 'object' && event.detail !== null;
}

export function attachEpubSanitizer(book: FoliateBook): void {
  const target = book.transformTarget;
  if (!target) {
    return;
  }

  target.addEventListener('data', (event) => {
    if (!isTransformEvent(event)) {
      return;
    }

    const detail = event.detail;
    const rawData = detail.data;
    const rawType = detail.type;

    detail.data = Promise.all([Promise.resolve(rawData), Promise.resolve(rawType)]).then(
      async ([resolvedData, resolvedType]) => {
        const mime = resolvedType.split(';')[0]?.trim().toLowerCase() ?? '';
        if (mime.includes('javascript') || mime.includes('ecmascript')) {
          return '';
        }
        if (!MARKUP_MIME_TYPES.has(mime)) {
          return resolvedData;
        }
        if (typeof resolvedData === 'string') {
          return sanitizeEpubMarkup(resolvedData, mime);
        }
        if (resolvedData instanceof Blob) {
          const text = await resolvedData.text();
          return sanitizeEpubMarkup(text, mime);
        }
        const text = new TextDecoder().decode(resolvedData);
        return sanitizeEpubMarkup(text, mime);
      },
    );
  });
}
