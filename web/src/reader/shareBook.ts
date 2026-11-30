export function supportsFileShare(): boolean {
  return (
    typeof navigator !== 'undefined' &&
    typeof navigator.share === 'function' &&
    typeof navigator.canShare === 'function'
  );
}

function parseFileNameFromDisposition(header: string | null, fallback: string): string {
  if (!header) {
    return fallback;
  }

  const utf8Match = /filename\*=UTF-8''([^;]+)/i.exec(header);
  if (utf8Match?.[1]) {
    try {
      return decodeURIComponent(utf8Match[1].trim());
    } catch {
      return fallback;
    }
  }

  const plainMatch = /filename="?([^";]+)"?/i.exec(header);
  return plainMatch?.[1]?.trim() || fallback;
}

export async function shareOrDownloadEbook(
  downloadUrl: string,
  title: string,
  formatLabel: string | null | undefined,
): Promise<'shared' | 'cancelled' | 'downloaded'> {
  const response = await fetch(downloadUrl, { credentials: 'include' });
  if (!response.ok) {
    throw new Error(`Could not fetch eBook (${String(response.status)}).`);
  }

  const blob = await response.blob();
  const ext = (formatLabel ?? 'epub').toLowerCase();
  const fallbackName = `${title}.${ext === 'ebook' ? 'epub' : ext}`;
  const fileName = parseFileNameFromDisposition(
    response.headers.get('content-disposition'),
    fallbackName,
  );
  const contentType = response.headers.get('content-type') || blob.type || 'application/epub+zip';
  const file = new File([blob], fileName, { type: contentType });

  if (supportsFileShare() && navigator.canShare({ files: [file] })) {
    try {
      await navigator.share({ files: [file], title });
      return 'shared';
    } catch (err) {
      if (err instanceof DOMException && err.name === 'AbortError') {
        return 'cancelled';
      }
    }
  }

  const objectUrl = URL.createObjectURL(blob);
  try {
    const anchor = document.createElement('a');
    anchor.href = objectUrl;
    anchor.download = fileName;
    document.body.appendChild(anchor);
    anchor.click();
    anchor.remove();
  } finally {
    URL.revokeObjectURL(objectUrl);
  }
  return 'downloaded';
}
