import { common, ConfigurationConstant, wantConstant } from '@kit.AbilityKit';
import { fileIo as fs, fileUri, picker } from '@kit.CoreFileKit';
import { BusinessError } from '@kit.BasicServicesKit';
import { Attachment, canonical, Direction } from '../model/Protocol';
import { encode, Settings, sha256, Store, writeBytes } from '../model/Store';
import { normalize, SyncResult, WebDav } from '../model/WebDav';

function copySettings(s: Settings): Settings {
  return { dark: s.dark, enabled: s.enabled, automatic: s.automatic, url: s.url, user: s.user, secretAlias: s.secretAlias, baseHash: s.baseHash };
}
function friendly(error: Object): string {
  const e = error as BusinessError;
  if (e.code === 2300047) return '服务器发生重定向，请填写最终的 WebDAV 文件地址';
  if (e.code === 2300028) return '网络连接超时，请稍后重试';
  return e.message || '操作失败，请重试';
}
@Entry
@Component
struct Index {
  @State body: string = '';
  @State files: Attachment[] = [];
  @State dark: boolean = false;
  @State status: string = '正在读取便签…';
  @State ready: boolean = false;
  @State busy: boolean = false;
  @State settingsVisible: boolean = false;
  @State cloudEnabled: boolean = false;
  @State automatic: boolean = true;
  @State address: string = '';
  @State username: string = '';
  @State password: string = '';
  @State settingsStatus: string = '';
  @State conflictVisible: boolean = false;
  @State remotePreview: string = '';
  @StorageLink('deskNoteForeground') @Watch('foregroundChanged') foreground: boolean = true;
  private store?: Store;
  private text: string = '';
  private saved: string = '';
  private saveTimer: number = -1;
  private syncTimer: number = -1;
  private conflict?: SyncResult;
  private conflictLocal: string = '';
  private context(): common.UIAbilityContext { return this.getUIContext().getHostContext() as common.UIAbilityContext; }
  private paper(): string { return this.dark ? '#1E2026' : '#FBFAF7'; }
  private ink(): string { return this.dark ? '#ECECF0' : '#25262B'; }
  private muted(): string { return this.dark ? '#ACAFBA' : '#737780'; }
  private panel(): string { return this.dark ? '#292C34' : '#F0EEE8'; }
  private accent(): string { return this.dark ? '#9EBBFF' : '#365FC5'; }
  aboutToAppear(): void {
    try {
      this.store = new Store(this.context());
      this.display(this.store.load()); this.saved = this.text;
      this.dark = this.store.settings.dark; this.applyTheme(); this.ready = true;
      this.status = '内容自动保存到此设备'; this.queueSync();
    } catch (error) { this.status = '读取失败：' + friendly(error); }
  }
  aboutToDisappear(): void { this.save(false); this.clearTimers(); }
  private clearTimers(): void { clearTimeout(this.saveTimer); clearTimeout(this.syncTimer); }
  private foregroundChanged(): void {
    if (!this.foreground) { this.clearTimers(); this.save(false); }
    else if (this.ready) this.queueSync();
  }
  private applyTheme(): void {
    this.context().getApplicationContext().setColorMode(this.dark ? ConfigurationConstant.ColorMode.COLOR_MODE_DARK : ConfigurationConstant.ColorMode.COLOR_MODE_LIGHT);
  }
  private display(text: string): void {
    this.text = canonical(text);
    if (!this.store) return;
    this.files = this.store.list(this.text);
    const markers = new Set(this.files.map((a: Attachment) => a.marker));
    this.body = this.text.split('\n').filter((line: string) => !markers.has(line.trim())).join('\n').replace(/\n+$/g, '');
  }
  private edited(value: string): void {
    if (!this.ready || this.busy || value === this.body) return;
    this.body = value; this.compose();
  }
  private compose(): void {
    this.text = canonical(this.body);
    if (this.files.length) this.text += (this.text ? '\n\n' : '') + this.files.map((a: Attachment) => a.marker).join('\n');
    this.status = '正在保存…'; clearTimeout(this.saveTimer);
    this.saveTimer = setTimeout(() => this.save(true), 600);
  }
  private save(auto: boolean): boolean {
    clearTimeout(this.saveTimer);
    if (!this.ready || !this.store) return false;
    if (this.text === this.saved) return true;
    try {
      this.store.save(this.text); this.saved = this.text;
      this.status = '已保存 ' + new Date().toLocaleTimeString();
      if (auto) this.queueSync();
      return true;
    } catch (error) { this.status = '保存失败：' + friendly(error); return false; }
  }
  private queueSync(): void {
    clearTimeout(this.syncTimer);
    if (this.foreground && this.store?.settings.enabled && this.store.settings.automatic && !this.settingsVisible && !this.conflictVisible) {
      this.syncTimer = setTimeout(() => { this.synchronize(); }, 1500);
    }
  }
  private async toggleTheme(): Promise<void> {
    if (!this.store || !this.save(false)) return;
    try {
      const next = copySettings(this.store.settings); next.dark = !this.dark;
      this.store.saveSettings(next); this.dark = next.dark; this.applyTheme();
    } catch (error) { this.status = friendly(error); }
  }
  private async openSettings(): Promise<void> {
    if (!this.store || !this.save(false)) return;
    clearTimeout(this.syncTimer); this.busy = true;
    try {
      const s = this.store.settings;
      this.password = await this.store.password(); this.cloudEnabled = s.enabled; this.automatic = s.automatic;
      this.address = s.url; this.username = s.user; this.settingsStatus = ''; this.settingsVisible = true;
    } catch (error) { this.status = friendly(error); }
    finally { this.busy = false; }
  }
  private async saveSettings(): Promise<void> {
    if (!this.store) return;
    this.busy = true;
    try {
      const next = copySettings(this.store.settings);
      next.enabled = this.cloudEnabled; next.automatic = this.automatic;
      next.url = this.address.trim() ? normalize(this.address) : '';
      if (next.enabled && !next.url) throw new Error('请填写 WebDAV note.txt 完整地址');
      next.user = this.username.trim(); await this.store.configure(next, this.password);
      this.password = ''; this.settingsVisible = false; this.status = '云设置已保存'; this.queueSync();
    } catch (error) { this.settingsStatus = friendly(error); }
    finally { this.busy = false; }
  }
  private async testConnection(): Promise<void> {
    if (!this.store) return;
    this.busy = true;
    try {
      const next = copySettings(this.store.settings); next.url = normalize(this.address); next.user = this.username.trim();
      const remote = await new WebDav(next, this.password, this.store).remote();
      this.settingsStatus = remote === null ? '已连接，远端尚无 note.txt；同步时创建' : '已连接，成功读取远端便签';
    } catch (error) { this.settingsStatus = friendly(error); }
    finally { this.busy = false; }
  }
  private async synchronize(choice?: Direction): Promise<void> {
    if (this.busy || !this.store || !this.save(false)) return;
    if (!this.store.settings.enabled) { await this.openSettings(); return; }
    if (choice && this.conflictLocal !== this.text) { this.conflictVisible = false; this.status = '本地内容已变化，请重新同步'; return; }
    clearTimeout(this.syncTimer); this.busy = true; this.status = '正在同步…';
    try {
      const settings = copySettings(this.store.settings);
      const client = new WebDav(settings, await this.store.password(), this.store);
      const expected = this.conflict?.remote === null ? 'missing' : (this.conflict?.remote?.fingerprint || '');
      const result = await client.sync(this.text, choice, expected);
      if (result.direction === 'conflict') {
        this.conflict = result; this.conflictLocal = this.text; this.remotePreview = result.remote?.text || '（远端便签不存在）';
        this.conflictVisible = true; this.status = '两端均有修改，请选择保留的版本'; return;
      }
      if (result.text !== this.text) {
        this.store.backup(this.text); this.store.save(result.text); this.display(result.text); this.saved = this.text;
      }
      settings.baseHash = await sha256(result.text); this.store.saveSettings(settings);
      this.conflictVisible = false; this.conflict = undefined;
      this.status = (result.direction === 'upload' ? '已上传' : result.direction === 'download' ? '已下载' : '内容已一致') + ' · ' + new Date().toLocaleTimeString();
    } catch (error) { this.status = '同步失败：' + friendly(error); }
    finally { this.busy = false; }
  }
  private async addAttachment(): Promise<void> {
    if (!this.store || !this.save(false)) return;
    this.busy = true;
    try {
      const uris = await new picker.DocumentViewPicker(this.context()).select({ maxSelectNumber: 1 });
      if (!uris.length) return;
      const marker = await this.store.importFile(uris[0]); this.files = this.files.concat(this.store.list(marker));
      this.compose(); this.save(true);
    } catch (error) { this.status = '导入失败：' + friendly(error); }
    finally { this.busy = false; }
  }
  private async openAttachment(a: Attachment): Promise<void> {
    if (!this.store) return;
    this.busy = true;
    try {
      if (!(await this.store.verified(a))) {
        if (!this.store.settings.enabled) throw new Error('附件不在本机，请配置云同步后下载');
        await new WebDav(this.store.settings, await this.store.password(), this.store).downloadAttachment(a);
      }
      await this.context().startAbility({ action: 'ohos.want.action.viewData', uri: fileUri.getUriFromPath(this.store.path(a)), flags: wantConstant.Flags.FLAG_AUTH_READ_URI_PERMISSION });
    } catch (error) { this.status = '打开失败：' + friendly(error) + '；可使用“导出”保存附件'; }
    finally { this.busy = false; }
  }
  private async exportFile(a?: Attachment): Promise<void> {
    if (!this.store || !this.save(false)) return;
    this.busy = true;
    try {
      if (a && !(await this.store.verified(a))) {
        if (!this.store.settings.enabled) throw new Error('附件不在本机，请配置云同步');
        await new WebDav(this.store.settings, await this.store.password(), this.store).downloadAttachment(a);
      }
      const uris = await new picker.DocumentViewPicker(this.context()).save({ newFileNames: [a ? a.name : 'note.txt'] });
      if (!uris.length) return;
      if (a) {
        const target = fs.openSync(uris[0], fs.OpenMode.READ_WRITE | fs.OpenMode.TRUNC);
        try { fs.copyFileSync(this.store.path(a), target.fd); } finally { fs.closeSync(target); }
      } else writeBytes(uris[0], encode(this.text));
      this.status = '已导出';
    } catch (error) { this.status = '导出失败：' + friendly(error); }
    finally { this.busy = false; }
  }
  private removeAttachment(index: number): void {
    this.getUIContext().showAlertDialog({ title: '移除附件？', message: '从便签中移除此附件记录，已导出的文件不受影响。',
      primaryButton: { value: '取消', action: () => {} },
      secondaryButton: { value: '移除', action: () => { this.files = this.files.filter((_a: Attachment, i: number) => i !== index); this.compose(); this.save(true); } } });
  }
  @Builder
  private cloudPanel() {
    Column({ space: 16 }) {
      Text('云同步设置').fontSize(24).fontWeight(FontWeight.Bold).fontColor(this.ink()).width('100%')
      Row() {
        Text('启用 WebDAV 同步').fontColor(this.ink()).layoutWeight(1)
        Toggle({ type: ToggleType.Switch, isOn: this.cloudEnabled }).enabled(!this.busy).onChange((v: boolean) => { this.cloudEnabled = v; })
      }.width('100%')
      TextInput({ text: this.address, placeholder: 'https://服务器/dav/DeskNote/note.txt' }).id('cloud-url').enabled(!this.busy).onChange((v: string) => { this.address = v; })
      TextInput({ text: this.username, placeholder: '用户名' }).id('cloud-user').enabled(!this.busy).onChange((v: string) => { this.username = v; })
      TextInput({ text: this.password, placeholder: '应用密码' }).id('cloud-password').type(InputType.Password).enabled(!this.busy).onChange((v: string) => { this.password = v; })
      Row() {
        Text('启动、回到前台和保存后自动同步').fontColor(this.ink()).layoutWeight(1)
        Toggle({ type: ToggleType.Switch, isOn: this.automatic }).enabled(!this.busy).onChange((v: boolean) => { this.automatic = v; })
      }.width('100%')
      Text('与电脑、Android 使用相同的 note.txt 地址即可同步。公网使用 HTTPS；局域网 HTTP 不加密传输。').fontColor(this.muted()).fontSize(13).width('100%')
      Text(this.settingsStatus).fontColor(this.accent()).fontSize(14).width('100%')
      Row({ space: 12 }) {
        Button('取消').enabled(!this.busy).onClick(() => { this.password = ''; this.settingsVisible = false; })
        Button('测试连接').id('cloud-test').enabled(!this.busy).onClick(() => { this.testConnection(); })
        Button('保存').id('cloud-save').enabled(!this.busy).onClick(() => { this.saveSettings(); })
      }.width('100%').justifyContent(FlexAlign.End)
    }.width('90%').constraintSize({ maxWidth: 640 }).padding(28).borderRadius(24).backgroundColor(this.paper())
  }
  @Builder
  private conflictPanel() {
    Column({ space: 14 }) {
      Text('两端都有修改').fontSize(23).fontWeight(FontWeight.Bold).fontColor(this.ink())
      Text('本地内容已保存。选择版本前会再次检查远端是否变化。').fontSize(14).fontColor(this.muted())
      Row({ space: 12 }) {
        Column({ space: 8 }) {
          Text('本地').fontColor(this.ink())
          Scroll() { Text(this.conflictLocal).fontColor(this.ink()).width('100%') }.height(230)
        }.layoutWeight(1)
        Column({ space: 8 }) {
          Text('远端').fontColor(this.ink())
          Scroll() { Text(this.remotePreview).fontColor(this.ink()).width('100%') }.height(230)
        }.layoutWeight(1)
      }
      Row({ space: 12 }) {
        Button('取消').enabled(!this.busy).onClick(() => { this.conflictVisible = false; this.conflict = undefined; this.status = '已取消同步，本地内容保留'; })
        Button('保留本地').enabled(!this.busy).onClick(() => { this.synchronize('upload'); })
        Button('使用远端').enabled(!this.busy).onClick(() => { this.synchronize('download'); })
      }
    }.width('90%').constraintSize({ maxWidth: 780 }).padding(28).borderRadius(24).backgroundColor(this.paper())
  }
  build() {
    Stack() {
      Column() {
        Row({ space: 10 }) {
          Text('便签').fontSize(28).fontWeight(FontWeight.Bold).fontColor(this.ink()).layoutWeight(1)
          Button(this.dark ? '亮色' : '暗色').id('theme-button').fontColor(this.accent()).backgroundColor(this.panel()).height(42)
            .enabled(this.ready && !this.busy).onClick(() => { this.toggleTheme(); })
          Button('导出便签').fontColor(this.accent()).backgroundColor(this.panel()).height(42)
            .enabled(this.ready && !this.busy).onClick(() => { this.exportFile(); })
        }.width('100%').padding({ left: 24, right: 24, top: 20, bottom: 14 })
        TextArea({ text: this.body, placeholder: '随手记点什么…' }).id('note-editor').layoutWeight(1).width('100%')
          .fontSize(19).fontColor(this.ink()).placeholderColor(this.muted()).backgroundColor(this.paper())
          .borderRadius(0).padding({ left: 24, right: 24, top: 12, bottom: 24 }).textAlign(TextAlign.Start)
          .enabled(this.ready && !this.busy && !this.settingsVisible && !this.conflictVisible).onChange((v: string) => { this.edited(v); })
        if (this.files.length) {
          List({ space: 6 }) {
            ForEach(this.files, (a: Attachment, index: number) => {
              ListItem() {
                Row({ space: 8 }) {
                  Text('📎 ' + a.name).fontColor(this.accent()).fontSize(15).layoutWeight(1).maxLines(1).textOverflow({ overflow: TextOverflow.Ellipsis })
                    .onClick(() => { if (!this.busy) this.openAttachment(a); })
                  Text((a.size / 1024).toFixed(1) + ' KB').fontColor(this.muted()).fontSize(12)
                  Button('导出').fontColor(this.accent()).backgroundColor(this.panel()).enabled(!this.busy).onClick(() => { this.exportFile(a); })
                  Button('移除').fontColor(this.accent()).backgroundColor(this.panel()).enabled(!this.busy).onClick(() => { this.removeAttachment(index); })
                }.padding({ left: 24, right: 24, top: 4, bottom: 4 }).width('100%')
              }
            }, (a: Attachment, index: number) => a.id + ':' + a.name + ':' + index)
          }.height(Math.min(180, this.files.length * 58)).width('100%').backgroundColor(this.panel())
        }
        Column({ space: 10 }) {
          Text(this.status).id('note-status').fontSize(13).fontColor(this.muted()).width('100%')
          Row({ space: 12 }) {
            Button('附件').id('attachment-button').fontColor(this.accent()).backgroundColor(this.panel()).height(42)
              .enabled(this.ready && !this.busy).onClick(() => { this.addAttachment(); })
            Button(this.busy ? '处理中…' : '同步').id('sync-button').fontColor(this.accent()).backgroundColor(this.panel()).height(42)
              .enabled(this.ready && !this.busy).onClick(() => { this.synchronize(); })
            Button('云设置').id('settings-button').fontColor(this.accent()).backgroundColor(this.panel()).height(42)
              .enabled(this.ready && !this.busy).onClick(() => { this.openSettings(); })
            Blank()
            Text('DeskNote 1.4.3').fontSize(12).fontColor(this.muted())
          }.width('100%')
        }.width('100%').padding({ left: 24, right: 24, top: 12, bottom: 20 }).backgroundColor(this.panel())
      }.width('100%').height('100%').backgroundColor(this.paper())
      if (this.settingsVisible || this.conflictVisible) {
        Column().width('100%').height('100%').backgroundColor('#66000000')
        if (this.settingsVisible) { this.cloudPanel() } else { this.conflictPanel() }
      }
    }.width('100%').height('100%').backgroundColor(this.paper())
  }
}
