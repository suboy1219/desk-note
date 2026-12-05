import { common } from '@kit.AbilityKit';
import { fileIo as fs, fileUri, hash } from '@kit.CoreFileKit';
import { util } from '@kit.ArkTS';
import { cryptoFramework } from '@kit.CryptoArchitectureKit';
import { asset } from '@kit.AssetStoreKit';
import { Attachment, attachments, canonical, MAX_FILE, MAX_NOTE, safeName } from './Protocol';

export interface Settings {
  dark: boolean;
  enabled: boolean;
  automatic: boolean;
  url: string;
  user: string;
  secretAlias: string;
  baseHash: string;
}
export function defaults(): Settings {
  return { dark: false, enabled: false, automatic: true, url: '', user: '', secretAlias: '', baseHash: '' };
}
export function encode(text: string): Uint8Array {
  // The native encoder returns undefined for an empty input on some SDKs.
  return text.length ? new util.TextEncoder().encodeInto(text) : new Uint8Array(0);
}
export function decode(bytes: Uint8Array): string {
  return bytes.length ? new util.TextDecoder('utf-8', { fatal: true }).decodeToString(bytes) : '';
}
export function base64(text: string): string { return new util.Base64Helper().encodeToStringSync(encode(text)); }
export function decodeName(value: string): string {
  let encoded = value.replace(/-/g, '+').replace(/_/g, '/');
  while (encoded.length % 4) encoded += '=';
  return decode(new util.Base64Helper().decodeSync(encoded));
}
export function makeMarker(id: string, size: number, name: string): string {
  return '[[desknote-attachment-v1|' + id + '|' + size + '|' + base64(safeName(name)).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/g, '') + ']]';
}
export async function sha256(text: string): Promise<string> {
  const md = cryptoFramework.createMd('SHA256');
  const bytes = encode(canonical(text));
  if (bytes.length) await md.update({ data: bytes });
  const value = await md.digest();
  return Array.from(value.data).map((b: number) => b.toString(16).padStart(2, '0')).join('');
}
export function readBytes(path: string, limit: number): Uint8Array {
  const file = fs.openSync(path, fs.OpenMode.READ_ONLY);
  try {
    const size = fs.statSync(file.fd).size;
    if (size > limit) throw new Error('文件超过允许的大小');
    const buffer = new ArrayBuffer(size);
    let offset = 0;
    while (offset < size) {
      const part = new ArrayBuffer(Math.min(65536, size - offset));
      const count = fs.readSync(file.fd, part, { length: part.byteLength });
      if (!count) throw new Error('文件读取不完整');
      new Uint8Array(buffer).set(new Uint8Array(part, 0, count), offset);
      offset += count;
    }
    return new Uint8Array(buffer);
  } finally { fs.closeSync(file); }
}
export function writeBytes(path: string, bytes: Uint8Array): void {
  const file = fs.openSync(path, fs.OpenMode.CREATE | fs.OpenMode.READ_WRITE | fs.OpenMode.TRUNC);
  try {
    if (bytes.byteLength && fs.writeSync(file.fd, bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength)) !== bytes.byteLength) {
      throw new Error('文件未完整写入');
    }
    fs.fsyncSync(file.fd);
  } finally { fs.closeSync(file); }
}
export function writeAtomic(path: string, bytes: Uint8Array): void {
  const temp = path + '.tmp';
  try { writeBytes(temp, bytes); fs.renameSync(temp, path); }
  finally { if (fs.accessSync(temp)) fs.unlinkSync(temp); }
}
export class Store {
  readonly root: string;
  settings: Settings = defaults();
  constructor(context: common.UIAbilityContext) { this.root = context.filesDir; }
  load(): string {
    const path = this.root + '/settings.json';
    if (fs.accessSync(path)) {
      const saved = JSON.parse(decode(readBytes(path, MAX_NOTE))) as Settings;
      if (typeof saved.dark !== 'boolean' || typeof saved.enabled !== 'boolean' || typeof saved.automatic !== 'boolean' ||
        typeof saved.url !== 'string' || typeof saved.user !== 'string' || typeof saved.secretAlias !== 'string' || typeof saved.baseHash !== 'string') {
        throw new Error('设置文件损坏，请先备份应用数据');
      }
      this.settings = saved;
    }
    const note = this.root + '/note.txt';
    return fs.accessSync(note) ? canonical(decode(readBytes(note, MAX_NOTE))) : '';
  }
  save(text: string): void {
    const bytes = encode(canonical(text));
    if (bytes.length > MAX_NOTE) throw new Error('便签超过 2 MB，请减少内容后保存');
    writeAtomic(this.root + '/note.txt', bytes);
  }
  saveSettings(next: Settings): void {
    writeAtomic(this.root + '/settings.json', encode(JSON.stringify(next)));
    this.settings = next;
  }
  backup(text: string): void { writeAtomic(this.root + '/note.before-sync.txt', encode(text)); }
  async password(): Promise<string> {
    if (!this.settings.secretAlias) return '';
    const query: asset.AssetMap = new Map();
    query.set(asset.Tag.ALIAS, encode(this.settings.secretAlias));
    query.set(asset.Tag.RETURN_TYPE, asset.ReturnType.ALL);
    const result = await asset.query(query);
    if (result.length !== 1) throw new Error('无法读取云同步密码，请重新保存云设置');
    return decode(result[0].get(asset.Tag.SECRET) as Uint8Array);
  }
  async configure(next: Settings, password: string): Promise<void> {
    const previous = this.settings;
    const oldPassword = await this.password();
    if (password !== oldPassword) {
      next.secretAlias = password ? 'DeskNote.WebDAV.' + util.generateRandomUUID(true) : '';
      if (password) {
        const item: asset.AssetMap = new Map();
        item.set(asset.Tag.ALIAS, encode(next.secretAlias));
        item.set(asset.Tag.SECRET, encode(password));
        item.set(asset.Tag.ACCESSIBILITY, asset.Accessibility.DEVICE_UNLOCKED);
        item.set(asset.Tag.SYNC_TYPE, asset.SyncType.NEVER);
        await asset.add(item);
      }
    }
    if (next.url !== previous.url || next.user !== previous.user || oldPassword !== password) next.baseHash = '';
    this.saveSettings(next);
    if (previous.secretAlias && previous.secretAlias !== next.secretAlias) {
      const query: asset.AssetMap = new Map();
      query.set(asset.Tag.ALIAS, encode(previous.secretAlias));
      try { await asset.remove(query); } catch (_) { /* Old, unreferenced secret can be cleaned later. */ }
    }
  }
  path(a: Attachment): string { return this.root + '/attachments/' + a.id + '/a_' + safeName(a.name); }
  async verified(a: Attachment): Promise<boolean> {
    const path = this.path(a);
    return fs.accessSync(path) && fs.statSync(path).size === a.size && (await hash.hash(path, 'sha256')).toLowerCase() === a.id;
  }
  async importFile(uri: string): Promise<string> {
    const source = fs.openSync(uri, fs.OpenMode.READ_ONLY);
    const temp = this.root + '/import.tmp';
    let size = 0;
    try {
      size = fs.statSync(source.fd).size;
      if (size > MAX_FILE) throw new Error('附件不能超过 100 MB');
      fs.copyFileSync(source.fd, temp);
    } finally { fs.closeSync(source); }
    try {
      const id = (await hash.hash(temp, 'sha256')).toLowerCase();
      const name = safeName(new fileUri.FileUri(uri).name);
      const a: Attachment = { id: id, size: size, name: name, marker: '', start: 0, end: 0 };
      fs.mkdirSync(this.root + '/attachments/' + id, true);
      fs.renameSync(temp, this.path(a));
      return makeMarker(id, size, name);
    } finally { if (fs.accessSync(temp)) fs.unlinkSync(temp); }
  }
  async putAttachment(a: Attachment, bytes: Uint8Array): Promise<void> {
    if (bytes.length !== a.size) throw new Error('附件大小校验失败');
    fs.mkdirSync(this.root + '/attachments/' + a.id, true);
    const temp = this.path(a) + '.download';
    try {
      writeBytes(temp, bytes);
      if ((await hash.hash(temp, 'sha256')).toLowerCase() !== a.id) throw new Error('附件内容校验失败');
      fs.renameSync(temp, this.path(a));
    } finally { if (fs.accessSync(temp)) fs.unlinkSync(temp); }
  }
  list(text: string): Attachment[] { return attachments(text, decodeName); }
}
