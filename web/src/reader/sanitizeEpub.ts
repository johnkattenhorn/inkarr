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
  'foreignobject',
  'set',
  'animate',
  'animatemotion',
  'animatetransform',
  'handler',
  'listener',
]);

const URL_LOCAL_NAMES = new Set([
  'href',
  'src',
  'srcset',
  'action',
  'formaction',
  'poster',
  'data',
  'ping',
  'cite',
  'background',
  'longdesc',
]);

const MARKUP_MIME_TYPES = new Set([
  'application/xhtml+xml',
  'text/html',
  'image/svg+xml',
  'application/xml',
  'text/xml',
  'application/mathml+xml',
]);

const SAFE_DATA_IMAGE_RE =
  /^data:(?:image\/(?:png|jpeg|jpg|gif|webp|avif)|font\/(?:woff2?|ttf|otf));/i;
const CSS_IMPORT_RE = /@import\b[^;]*(?:;|$)/gi;
const CSS_URL_RE = /url\(\s*(?:"([^"]*)"|'([^']*)'|([^)\s'"]*))\s*\)/gi;
const CSS_IMAGE_SET_RE = /(?:-webkit-)?image-set\([^)]*\)/gi;

function normalizeUriForCheck(rawValue: string): string {
  let normalized = '';
  for (const ch of rawValue) {
    const code = ch.charCodeAt(0);
    if (code > 0x20 && code !== 0x7f) {
      normalized += ch.toLowerCase();
    }
  }
  return normalized;
}

function isDangerousScheme(normalized: string): boolean {
  return (
    normalized.startsWith('javascript:') ||
    normalized.startsWith('vbscript:') ||
    normalized.startsWith('data:text/html') ||
    normalized.startsWith('data:application/xhtml') ||
    normalized.startsWith('data:image/svg+xml')
  );
}

function isAllowedInternalResourceUri(rawValue: string): boolean {
  const normalized = normalizeUriForCheck(rawValue);
  if (normalized.length === 0 || normalized.startsWith('#')) {
    return true;
  }
  if (isDangerousScheme(normalized)) {
    return false;
  }
  if (normalized.startsWith('blob:') || SAFE_DATA_IMAGE_RE.test(normalized)) {
    return true;
  }
  // Reject outbound http(s), protocol-relative, and root-relative same-origin URLs
  // so untrusted EPUBs cannot beacon externally or trigger authenticated same-origin GETs.
  if (
    normalized.startsWith('http:') ||
    normalized.startsWith('https:') ||
    normalized.startsWith('//') ||
    normalized.startsWith('/') ||
    /^[a-z][a-z0-9+.-]*:/i.test(normalized)
  ) {
    return false;
  }
  return true;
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

export function sanitizeEpubCss(css: string): string {
  const unescaped = css.replace(/\\([0-9a-f]{1,6})\s?/gi, (_m, hex: string) => {
    const cp = Number.parseInt(hex, 16);
    return Number.isFinite(cp) && cp > 0 && cp <= 0x10ffff ? String.fromCodePoint(cp) : '';
  });
  return unescaped
    .replace(CSS_IMPORT_RE, '')
    .replace(CSS_IMAGE_SET_RE, 'none')
    .replace(CSS_URL_RE, (_match, q1?: string, q2?: string, bare?: string) => {
      const target = q1 ?? q2 ?? bare ?? '';
      return isAllowedInternalResourceUri(target) ? _match : 'none';
    });
}

function isAllowedSrcset(rawValue: string): boolean {
  for (const part of rawValue.split(',')) {
    const candidate = part.trim().split(/\s+/)[0] ?? '';
    if (candidate && !isAllowedInternalResourceUri(candidate)) {
      return false;
    }
  }
  return true;
}

function stripProcessingInstructions(root: Node): void {
  for (const child of Array.from(root.childNodes)) {
    if (child.nodeType === Node.PROCESSING_INSTRUCTION_NODE) {
      child.parentNode?.removeChild(child);
    } else if (child.hasChildNodes()) {
      stripProcessingInstructions(child);
    }
  }
}

function sanitizeElementAttributes(el: Element, tag: string): void {
  const isAnchor = tag === 'a' || tag === 'area';
  for (const attr of Array.from(el.attributes)) {
    const fullName = attr.name.toLowerCase();
    const localName = attr.localName.toLowerCase();
    if (fullName.startsWith('on') || localName.startsWith('on') || localName === 'srcdoc') {
      el.removeAttribute(attr.name);
      continue;
    }
    if (localName === 'style') {
      el.setAttribute(attr.name, sanitizeEpubCss(attr.value));
      continue;
    }
    if (!URL_LOCAL_NAMES.has(localName)) {
      continue;
    }
    const normalized = normalizeUriForCheck(attr.value);
    if (isAnchor && localName === 'href') {
      if (isDangerousScheme(normalized) || normalized.startsWith('data:')) {
        el.removeAttribute(attr.name);
      }
    } else if (localName === 'srcset') {
      if (!isAllowedSrcset(attr.value)) {
        el.removeAttribute(attr.name);
      }
    } else if (!isAllowedInternalResourceUri(attr.value)) {
      el.removeAttribute(attr.name);
    }
  }
}

function sanitizeDomRoot(root: Document | DocumentFragment): void {
  stripProcessingInstructions(root);
  const elements =
    'getElementsByTagName' in root
      ? Array.from(root.getElementsByTagName('*'))
      : Array.from(root.querySelectorAll('*'));

  for (const el of elements) {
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
    if (tag === 'style' && el.textContent) {
      el.textContent = sanitizeEpubCss(el.textContent);
    }
    if (tag === 'template' && 'content' in el && el.content instanceof DocumentFragment) {
      sanitizeDomRoot(el.content);
    }
    sanitizeElementAttributes(el, tag);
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
  }

  sanitizeDomRoot(doc);
  return new XMLSerializer().serializeToString(doc);
}

function isTransformEvent(event: Event): event is CustomEvent<FoliateDataTransformDetail> {
  return 'detail' in event && typeof event.detail === 'object' && event.detail !== null;
}

async function decodeToText(data: string | Uint8Array | Blob): Promise<string> {
  if (typeof data === 'string') {
    return data;
  }
  if (data instanceof Blob) {
    return data.text();
  }
  return new TextDecoder().decode(data);
}

export function attachEpubSanitizer(book: FoliateBook): void {
  const target = book.transformTarget;
  if (!target) {
    throw new Error('Unsupported eBook format: missing sanitizer transform hook.');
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
        const typeStr = typeof resolvedType === 'string' ? resolvedType : '';
        const mime = typeStr.split(';')[0]?.trim().toLowerCase() ?? '';
        if (
          mime.includes('javascript') ||
          mime.includes('ecmascript') ||
          mime.includes('xslt') ||
          mime.includes('xsl')
        ) {
          return '';
        }
        if (mime === 'text/css') {
          return sanitizeEpubCss(await decodeToText(resolvedData));
        }
        if (MARKUP_MIME_TYPES.has(mime)) {
          return sanitizeEpubMarkup(await decodeToText(resolvedData), mime);
        }
        return resolvedData;
      },
    );
  });
}
