/** Lets the browser save a file that we already have. */
export function save(content: Blob, fileName: string): void {
  const url = URL.createObjectURL(content);
  const link = document.createElement('a');
  link.href = url;
  link.download = fileName;
  link.click();
  // Not at once: the browser may still have to start.
  setTimeout(() => {
    URL.revokeObjectURL(url);
  }, 60_000);
}

/** The name that the server gives a file; the encoded form when it is there, for other letters. */
export function fileNameFrom(header: string | null): string | null {
  if (!header) {
    return null;
  }
  const encoded = /filename\*=UTF-8''([^;]+)/i.exec(header)?.[1];
  if (encoded) {
    try {
      return decodeURIComponent(encoded);
    } catch {
      // Not encoded as it should be; try the plain name.
    }
  }
  return /filename="?([^";]+)"?/i.exec(header)?.[1]?.trim() ?? null;
}

/**
 * A name for a file of a map: its title without characters that file systems refuse, and the date.
 * The same as MapReport.FileName on the server.
 */
export function fileNameOf(title: string, date: Date, extension: string): string {
  let name = title
    .replace(/[^\p{L}\p{N} _-]/gu, ' ')
    .split(' ')
    .filter(Boolean)
    .join(' ');
  if (name.length > 60) {
    name = name.slice(0, 60).trimEnd();
  }
  return `${name || 'Map'} ${date.toISOString().slice(0, 10)}.${extension}`;
}
