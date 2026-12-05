// Run with Node and the TypeScript bundled with DevEco Studio. Platform adapters
// use an isolated temporary directory and scripted HTTP responses, never real accounts.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const vm = require('node:vm');
const crypto = require('node:crypto');
const studio = process.env.DEVECO_CLI_STUDIO_PATH || 'D:/tools/DevEcoStudio';
const ts = require(path.join(studio, 'sdk/default/openharmony/ets/build-tools/ets-loader/node_modules/typescript'));
const root = fs.mkdtempSync(path.join(os.tmpdir(), 'desknote-harmony-test-'));
const secrets = new Map();
const calls = [];
let responses = [];
let destroyed = 0;
let failRename = false;
const digest = bytes => crypto.createHash('sha256').update(bytes).digest('hex');
const fileAdapter = {
  OpenMode: { READ_ONLY: fs.constants.O_RDONLY, READ_WRITE: fs.constants.O_RDWR, CREATE: fs.constants.O_CREAT, TRUNC: fs.constants.O_TRUNC },
  accessSync: p => fs.existsSync(p),
  openSync: (p, mode) => ({ fd: fs.openSync(p, mode) }),
  closeSync: f => fs.closeSync(typeof f === 'number' ? f : f.fd),
  statSync: p => typeof p === 'number' ? fs.fstatSync(p) : fs.statSync(p),
  readSync: (fd, buffer, options) => fs.readSync(fd, Buffer.from(buffer), 0, options.length, null),
  writeSync: (fd, buffer) => fs.writeSync(fd, Buffer.from(buffer)),
  fsyncSync: fd => fs.fsyncSync(fd),
  renameSync: (from, to) => { if (failRename) throw new Error('simulated disk failure'); fs.renameSync(from, to); },
  unlinkSync: p => fs.unlinkSync(p),
  mkdirSync: p => fs.mkdirSync(p, { recursive: true }),
  copyFileSync: (from, to) => {
    const bytes = fs.readFileSync(from);
    fs.writeFileSync(to, bytes);
  }
};
const tags = { ALIAS: 1, SECRET: 2, RETURN_TYPE: 3, ACCESSIBILITY: 4, SYNC_TYPE: 5 };
const asset = {
  Tag: tags, Accessibility: { DEVICE_UNLOCKED: 2 }, SyncType: { NEVER: 0 }, ReturnType: { ALL: 0 },
  add: async item => { secrets.set(Buffer.from(item.get(tags.ALIAS)).toString(), item); },
  query: async q => {
    const value = secrets.get(Buffer.from(q.get(tags.ALIAS)).toString());
    if (!value) throw new Error('asset missing');
    return [value];
  },
  remove: async q => { secrets.delete(Buffer.from(q.get(tags.ALIAS)).toString()); }
};
const kits = {
  '@kit.AbilityKit': {},
  '@kit.CoreFileKit': { fileIo: fileAdapter, hash: { hash: async p => digest(fs.readFileSync(p)) }, fileUri: { FileUri: class { constructor(p) { this.name = path.basename(p); } } } },
  '@kit.ArkTS': { url: { URL }, util: {
    TextEncoder: class { encodeInto(text) { return text.length ? new TextEncoder().encode(text) : undefined; } },
    TextDecoder: class { constructor(_encoding, options) { this.decoder = new TextDecoder('utf-8', options); } decodeToString(bytes) { return this.decoder.decode(bytes); } },
    Base64Helper: class { encodeToStringSync(bytes) { return Buffer.from(bytes).toString('base64'); } decodeSync(text) { return new Uint8Array(Buffer.from(text, 'base64')); } },
    generateRandomUUID: () => crypto.randomUUID()
  } },
  '@kit.CryptoArchitectureKit': { cryptoFramework: { createMd: () => {
    const hash = crypto.createHash('sha256');
    return { update: async value => hash.update(value.data), digest: async () => ({ data: new Uint8Array(hash.digest()) }) };
  } } },
  '@kit.AssetStoreKit': { asset },
  '@kit.NetworkKit': { http: {
    RequestMethod: { GET: 'GET', PUT: 'PUT', HEAD: 'HEAD' }, HttpDataType: { ARRAY_BUFFER: 2 },
    createHttp: () => ({ request: async (uri, options) => {
      calls.push({ uri, options });
      assert.equal(options.maxRedirects, 0, 'credentials must never follow redirects');
      const next = responses.shift();
      assert.ok(next, 'unexpected network request');
      if (next instanceof Error) throw next;
      if (next.method) assert.equal(options.customMethod, next.method);
      const buffer = Buffer.from(next.body || '');
      return { responseCode: next.code || 200, header: next.etag ? { ETag: next.etag } : {}, result: buffer.buffer.slice(buffer.byteOffset, buffer.byteOffset + buffer.byteLength) };
    }, destroy: () => { destroyed++; } })
  } }
};
const cache = new Map();
function load(name) {
  if (cache.has(name)) return cache.get(name);
  const source = path.join(__dirname, '../entry/src/main/ets/model', name + (name === 'Protocol' ? '.ts' : '.ets'));
  const code = ts.transpileModule(fs.readFileSync(source, 'utf8'), { compilerOptions: { target: ts.ScriptTarget.ES2020, module: ts.ModuleKind.CommonJS } }).outputText;
  const module = { exports: {} };
  const requireModel = id => id.startsWith('./') ? load(id.slice(2)) : kits[id] || require(id);
  vm.runInThisContext('(function(require,module,exports){' + code + '\n})', { filename: source })(requireModel, module, module.exports);
  cache.set(name, module.exports);
  return module.exports;
}
const P = load('Protocol');
const S = load('Store');
const W = load('WebDav');
const cases = [];
const test = (name, fn) => cases.push({ name, fn });
test('canonical line endings and safe names', () => {
  assert.equal(P.canonical('a\r\nb\rc'), 'a\nb\nc');
  assert.equal(P.safeName('../a\\b?.txt '), '.._a_b_.txt');
  assert.ok(P.safeName('a'.repeat(200) + '.png').endsWith('.png'));
  assert.equal(P.safeName('...'), '附件');
});
test('cross-client Unicode attachment marker and malformed markers', () => {
  const marker = S.makeMarker('a'.repeat(64), 42, '中文 file.pdf');
  const a = P.attachments('hello\n  ' + marker + '\n', S.decodeName);
  assert.equal(a.length, 1); assert.equal(a[0].name, '中文 file.pdf'); assert.equal(a[0].size, 42);
  assert.equal(P.attachments(marker.replace('|42|', '|104857601|'), S.decodeName).length, 0);
  assert.equal(P.attachments('prefix ' + marker, S.decodeName).length, 0);
});
test('sync direction never silently resolves concurrent changes', () => {
  assert.equal(P.decide('a', null, '', 'a', ''), 'upload');
  assert.equal(P.decide('', null, '', '', ''), 'same');
  assert.equal(P.decide('a', 'b', '', 'a', 'b'), 'conflict');
  assert.equal(P.decide('', 'b', '', '', 'b'), 'download');
  assert.equal(P.decide('a', 'b', 'a', 'a', 'b'), 'download');
  assert.equal(P.decide('a', 'b', 'b', 'a', 'b'), 'upload');
  assert.equal(P.decide('a', 'b', 'c', 'a', 'b'), 'conflict');
});
test('HTTP is restricted to literal private addresses', () => {
  assert.equal(W.normalize('https://example.com/dav/'), 'https://example.com/dav/note.txt');
  for (const host of ['localhost', '127.0.0.1', '10.0.0.1', '192.168.1.2', '[::1]']) assert.ok(W.normalize('http://' + host + '/dav/'));
  for (const value of ['http://example.com/note.txt', 'https://a:b@example.com/note.txt', 'https://example.com/#x']) assert.throws(() => W.normalize(value));
});
const store = new S.Store({ filesDir: root });
test('atomic UTF-8 saves, multi-chunk reads and failed replacement', () => {
  assert.equal(store.load(), '');
  const text = '中'.repeat(50000);
  store.save(text); assert.equal(store.load(), text);
  failRename = true; assert.throws(() => store.save('replacement')); failRename = false;
  assert.equal(store.load(), text); assert.equal(fs.existsSync(path.join(root, 'note.txt.tmp')), false);
  assert.throws(() => store.save('a'.repeat(P.MAX_NOTE + 1)));
  assert.throws(() => S.decode(new Uint8Array([0xff])));
  store.save(''); assert.equal(store.load(), '');
});
test('empty note has a valid SHA-256 and round-trips UTF-8', async () => {
  assert.equal(await S.sha256(''), digest(''));
  assert.equal(S.decode(S.encode('')), '');
});
test('password is held by AssetStore, account changes reset sync base', async () => {
  const next = S.defaults(); next.enabled = true; next.url = 'https://example.com/note.txt'; next.user = 'test-user'; next.baseHash = 'old-base';
  await store.configure(next, 'dummy-test-password');
  assert.equal(await store.password(), 'dummy-test-password');
  assert.equal(store.settings.baseHash, '');
  assert.equal(fs.readFileSync(path.join(root, 'settings.json'), 'utf8').includes('dummy-test-password'), false);
  const reloaded = new S.Store({ filesDir: root }); reloaded.load(); assert.equal(await reloaded.password(), 'dummy-test-password');
});
function client(baseHash = '') { return new W.WebDav({ ...store.settings, baseHash }, 'dummy-test-password', store); }
function script(values) { responses = values; calls.length = 0; }
test('first upload is conditional and uses a PUT body', async () => {
  script([{ code: 404 }, { method: 'PUT', code: 201 }]);
  const result = await client().sync('hello\nworld');
  assert.equal(result.direction, 'upload');
  assert.equal(calls[1].options.header['If-None-Match'], '*');
  assert.equal(calls[1].options.method, 'PUT');
  assert.equal(Buffer.from(calls[1].options.extraData).toString(), 'hello\r\nworld');
});
test('download, first conflict, and weak ETag protection', async () => {
  script([{ body: '\ufeffremote\r\nline', etag: '"v1"' }]);
  assert.equal((await client().sync('')).text, 'remote\nline');
  script([{ body: 'remote', etag: '"v1"' }]);
  assert.equal((await client().sync('local')).direction, 'conflict');
  script([{ body: 'remote', etag: 'W/"v1"' }]);
  await assert.rejects(client(await S.sha256('remote')).sync('local'), /ETag/);
  assert.equal(calls.length, 1);
});
test('conditional update rejects concurrent server edits', async () => {
  script([{ body: 'remote', etag: '"v1"' }, { code: 412 }]);
  await assert.rejects(client(await S.sha256('remote')).sync('local'), /远端/);
  assert.equal(calls[1].options.header['If-Match'], '"v1"');
});
test('conflict resolution rechecks remote fingerprint', async () => {
  script([{ body: 'newer remote', etag: '"v2"' }]);
  assert.equal((await client().sync('local', 'upload', 'outdated-fingerprint')).direction, 'conflict');
  assert.equal(calls.length, 1);
});
test('network failures destroy handles and redirects cannot send a second request', async () => {
  const before = destroyed;
  script([new Error('redirect prohibited')]);
  await assert.rejects(client().remote(), /redirect/);
  assert.equal(destroyed, before + 1); assert.equal(calls.length, 1);
  script([{ code: 302 }]); await assert.rejects(client().remote(), /重定向/); assert.equal(calls.length, 1);
});
test('attachment download checks size and hash before replacing a file', async () => {
  const content = Buffer.from('attachment payload');
  const a = { id: digest(content), size: content.length, name: '中文.pdf', marker: '', start: 0, end: 0 };
  await store.putAttachment(a, new Uint8Array(content)); assert.equal(await store.verified(a), true);
  await assert.rejects(store.putAttachment(a, new Uint8Array(Buffer.from('bad'))), /大小/);
  await assert.rejects(store.putAttachment(a, new Uint8Array(content.length)), /内容/);
  assert.equal(await store.verified(a), true);
});
(async () => {
  try {
    for (const entry of cases) { await entry.fn(); console.log('PASS ' + entry.name); }
    console.log(`${cases.length} model tests passed`);
  } finally {
    const resolved = path.resolve(root);
    if (path.dirname(resolved) === path.resolve(os.tmpdir()) && path.basename(resolved).startsWith('desknote-harmony-test-')) fs.rmSync(resolved, { recursive: true, force: true });
  }
})().catch(error => { console.error(error); process.exitCode = 1; });
