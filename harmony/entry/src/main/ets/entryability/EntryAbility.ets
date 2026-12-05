import { UIAbility } from '@kit.AbilityKit';
import { window } from '@kit.ArkUI';
import { hilog } from '@kit.PerformanceAnalysisKit';
export default class EntryAbility extends UIAbility {
  onForeground(): void { AppStorage.setOrCreate('deskNoteForeground', true); }
  onBackground(): void { AppStorage.setOrCreate('deskNoteForeground', false); }
  onWindowStageCreate(stage: window.WindowStage): void {
    stage.loadContent('pages/Index', (error) => {
      if (error.code) hilog.error(0, 'DeskNote', 'Unable to load home page: %{public}d', error.code);
    });
  }
}
