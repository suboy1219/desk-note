import { http } from '@kit.NetworkKit';
import { url } from '@kit.ArkTS';
import { Attachment, canonical, decide, Direction, MAX_FILE, MAX_NOTE, privateHost, strongEtag } from './Protocol';
import { base64, decode, encode, readBytes, Settings, sha256, Store } from './Store';

export interface Remote { text: string; etag: string; fingerprint: string; }
export interface SyncResult { direction: Direction; text: string; remote: Remote | null; }
export function normalize(value: string): string {
  let parsed: url.URL;
  try { parsed = new url.URL(value.trim()); } catch (_) { throw new Error('请填写完整的 HTTPS WebDAV 文件地址'); }
  if ((parsed.protocol !== 'https:' && parsed.protocol !== 'http:') || !parsed.hostname) throw new Error('请填写 HTTPS 或局域网 HTTP 地址');
  if (parsed.username || parsed.password || parsed.hash) throw new Error('地址不能包含账号密码或 # 片段');
  if (parsed.protocol === 'http:' && !privateHost(parsed.hostname)) throw new Error('公网地址必须使用 HTTPS');
  if (parsed.pathname.endsWith('/')) parsed.pathname += 'note.txt';
  return parsed.toString();
}
function success(code: number): void {
  if (code >= 200 && code < 300) return;
  if (code === 401 || code === 403) throw new Error('认证失败或没有访问权限（' + code + '）');
  if (code === 409 || code === 412) throw new Error('远端已经变化，请重新同步；未覆盖远端');
  if (code >= 300 && code < 400) throw new Error('服务器发生重定向，请填写最终的 WebDAV 文件地址');
  throw new Error('WebDAV 请求失败（HTTP ' + code + '）');
}
function header(response: http.HttpResponse, name: string): string {
  const headers = response.header as Record<string, string>;
  for (const key of Object.keys(headers)) if (key.toLowerCase() === name.toLowerCase()) return String(headers[key]);
  return '';
}
export class WebDav {
  private readonly uri: string;
  private readonly settings: Settings;
  private readonly password: string;
  private readonly store: Store;
  constructor(settings: Settings, password: string, store: Store) {
    this.settings = settings; this.password = password; this.store = store;
    this.uri = normalize(settings.url);
  }
  private async request(uri: string, method: string, limit: number = MAX_NOTE,
    bytes?: Uint8Array, condition: string = '', value: string = ''): Promise<http.HttpResponse> {
    const request = http.createHttp();
    const headers: Record<string, string> = { 'User-Agent': 'DeskNote-Harmony/1.4.2', 'Accept-Encoding': 'identity' };
    if (this.settings.user || this.password) headers['Authorization'] = 'Basic ' + base64(this.settings.user + ':' + this.password);
    if (condition) headers[condition] = value;
    if (bytes) headers['Content-Type'] = uri === this.uri ? 'text/plain; charset=utf-8' : 'application/octet-stream';
    const options: http.HttpRequestOptions = {
      method: method === 'PUT' ? http.RequestMethod.PUT : method === 'HEAD' ? http.RequestMethod.HEAD : http.RequestMethod.GET,
      customMethod: method, header: headers,
      expectDataType: http.HttpDataType.ARRAY_BUFFER, maxLimit: Math.max(1, limit),
      maxRedirects: 0, usingCache: false, connectTimeout: 15000, readTimeout: 45000
    };
    if (bytes) options.extraData = bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength);
    try { return await request.request(uri, options); }
    finally { request.destroy(); }
  }
  async remote(): Promise<Remote | null> {
    const response = await this.request(this.uri, 'GET');
    if (response.responseCode === 404) return null;
    success(response.responseCode);
    let text = canonical(decode(new Uint8Array(response.result as ArrayBuffer)));
    if (text.startsWith('\ufeff')) text = text.substring(1);
    const etag = header(response, 'etag');
    return { text: text, etag: etag, fingerprint: etag + ':' + await sha256(text) };
  }
  private child(path: string): string {
    const parsed = new url.URL(this.uri);
    parsed.pathname = parsed.pathname.substring(0, parsed.pathname.lastIndexOf('/') + 1) + path.split('/').map((s: string) => encodeURIComponent(s)).join('/');
    return parsed.toString();
  }
  private async parents(uri: string): Promise<void> {
    const parsed = new url.URL(uri);
    const parts = parsed.pathname.split('/');
    let path = '/';
    for (let index = 1; index < parts.length - 1; index++) {
      path += parts[index] + '/';
      parsed.pathname = path;
      const response = await this.request(parsed.toString(), 'MKCOL');
      if (response.responseCode !== 405) success(response.responseCode);
    }
  }
  private async put(uri: string, bytes: Uint8Array, condition: string, value: string): Promise<void> {
    let response = await this.request(uri, 'PUT', MAX_NOTE, bytes, condition, value);
    if (response.responseCode === 404 || response.responseCode === 409) {
      await this.parents(uri);
      response = await this.request(uri, 'PUT', MAX_NOTE, bytes, condition, value);
    }
    success(response.responseCode);
  }
  private path(a: Attachment): string { return 'attachments/' + a.id + '/a_' + a.name; }
  async downloadAttachment(a: Attachment): Promise<void> {
    const response = await this.request(this.child(this.path(a)), 'GET', Math.min(MAX_FILE, Math.max(a.size, 1)));
    success(response.responseCode);
    await this.store.putAttachment(a, new Uint8Array(response.result as ArrayBuffer));
  }
  private async ensureAttachments(text: string, uploading: boolean): Promise<void> {
    const handled = new Set<string>();
    for (const a of this.store.list(text)) {
      const path = this.path(a);
      if (handled.has(path)) continue;
      handled.add(path);
      if (!(await this.store.verified(a))) await this.downloadAttachment(a);
      else if (uploading) {
        let response = await this.request(this.child(path), 'HEAD');
        if (response.responseCode === 405 || response.responseCode === 501) response = await this.request(this.child(path), 'GET', MAX_FILE);
        if (response.responseCode === 404) {
          await this.put(this.child(path), readBytes(this.store.path(a), MAX_FILE), 'If-None-Match', '*');
        } else success(response.responseCode);
      }
    }
  }
  async sync(local: string, choice?: Direction, expectedFingerprint: string = ''): Promise<SyncResult> {
    local = canonical(local);
    if (encode(local).length > MAX_NOTE) throw new Error('便签超过 2 MB，未同步');
    const remote = await this.remote();
    const localHash = await sha256(local);
    let direction = decide(local, remote === null ? null : remote.text, this.settings.baseHash, localHash, remote === null ? '' : await sha256(remote.text));
    if (choice) {
      if ((remote === null ? 'missing' : remote.fingerprint) !== expectedFingerprint) return { direction: 'conflict', text: local, remote: remote };
      direction = choice;
    }
    if (direction === 'conflict') return { direction: direction, text: local, remote: remote };
    const text = direction === 'download' && remote !== null ? remote.text : local;
    // Complete and verify referenced files before publishing or replacing note.txt.
    await this.ensureAttachments(text, direction !== 'download');
    if (direction === 'upload') {
      if (remote !== null && !strongEtag(remote.etag)) throw new Error('服务器未提供强 ETag，无法安全覆盖便签');
      await this.put(this.uri, encode(text.replace(/\n/g, '\r\n')), remote === null ? 'If-None-Match' : 'If-Match', remote === null ? '*' : remote.etag);
    }
    return { direction: direction, text: text, remote: remote };
  }
}
