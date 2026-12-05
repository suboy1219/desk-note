// Shared wire format with the Windows and Android clients. No platform dependencies.
export const MAX_NOTE = 2 * 1024 * 1024;
export const MAX_FILE = 100 * 1024 * 1024;
export type Direction = 'same' | 'upload' | 'download' | 'conflict';
export interface Attachment {
  id: string;
  size: number;
  name: string;
  marker: string;
  start: number;
  end: number;
}
export function canonical(text: string): string {
  return text.replace(/\r\n/g, '\n').replace(/\r/g, '\n');
}
export function safeName(value: string): string {
  let name = value.replace(/[\\/:*?"<>|\x00-\x1f\x7f\ufffc\ufffd]/g, '_').trim().replace(/[. ]+$/g, '');
  if (!name) name = '附件';
  if (name.length > 80) {
    const dot = name.lastIndexOf('.');
    const suffix = dot > 0 ? name.substring(dot).substring(0, 24) : '';
    name = name.substring(0, 80 - suffix.length) + suffix;
  }
  return name;
}
export function attachments(text: string, decodeName: (value: string) => string): Attachment[] {
  const value = canonical(text);
  const pattern = /^[\t ]*(\[\[desknote-attachment-v1\|([0-9a-f]{64})\|([0-9]+)\|([A-Za-z0-9_-]*)\]\])[\t ]*$/gm;
  const result: Attachment[] = [];
  let match = pattern.exec(value);
  while (match !== null) {
    try {
      const size = Number(match[3]);
      if (Number.isSafeInteger(size) && size >= 0 && size <= MAX_FILE) {
        const start = match.index + match[0].indexOf(match[1]);
        result.push({ id: match[2], size: size, name: safeName(decodeName(match[4])), marker: match[1], start: start, end: start + match[1].length });
      }
    } catch (_) { /* A malformed marker remains ordinary text. */ }
    match = pattern.exec(value);
  }
  return result;
}
export function decide(local: string, remote: string | null, base: string, localHash: string, remoteHash: string): Direction {
  if (remote === null) return local.length === 0 ? 'same' : 'upload';
  if (local === remote) return 'same';
  if (!base) return !local ? 'download' : !remote ? 'upload' : 'conflict';
  if (localHash === base) return 'download';
  if (remoteHash === base) return 'upload';
  return 'conflict';
}
export function strongEtag(value: string): boolean {
  return /^"[^"\r\n]*"$/.test(value);
}
export function privateHost(host: string): boolean {
  const h = host.toLowerCase();
  if (h === 'localhost' || h === '[::1]' || h === '::1') return true;
  if (/^\d+\.\d+\.\d+\.\d+$/.test(h)) {
    const n = h.split('.').map((part: string) => Number(part));
    if (n.some((v: number) => v > 255)) return false;
    return n[0] === 10 || n[0] === 127 || (n[0] === 192 && n[1] === 168) ||
      (n[0] === 172 && n[1] >= 16 && n[1] <= 31) || (n[0] === 169 && n[1] === 254);
  }
  return /^\[(fc|fd|fe80:)[0-9a-f:]+\]$/.test(h);
}
