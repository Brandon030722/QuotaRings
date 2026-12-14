import { Want } from '@kit.AbilityKit';
import { formBindingData, FormExtensionAbility, formInfo } from '@kit.FormKit';
import { hilog } from '@kit.PerformanceAnalysisKit';
import {
  createCardBindingData,
  loadCurrentState,
  updateAllForms,
  scheduleNextCardRefresh,
  SYNC_COALESCE_MS,
  SYNC_INTERVAL_MS,
  syncWithRelay
} from '../core/SyncService';
import { addFormId, removeFormId } from '../core/VaultStore';

const LOG_DOMAIN = 0x0000;
const LOG_TAG = 'QuotaFormAbility';

export default class QuotaFormAbility extends FormExtensionAbility {
  onAddForm(want: Want): formBindingData.FormBindingData {
    const formId = this.extractFormId(want);
    if (formId.length > 0) {
      addFormId(this.context, formId);
      this.restoreAndRefresh(formId);
    }
    // Wait for Asset Store authentication before displaying any reading.
    return createCardBindingData(null);
  }

  private async restoreAndRefresh(formId: string): Promise<void> {
    try {
      const cached = await loadCurrentState(this.context);
      if (cached !== null) {
        await updateAllForms(this.context, cached);
      }
    } catch (_err) {
      // Keep the placeholder when the device has not been unlocked.
    }
    this.refreshInBackground(formId, SYNC_COALESCE_MS);
  }

  onCastToNormalForm(formId: string): void {
    addFormId(this.context, formId);
  }

  onUpdateForm(formId: string): void {
    addFormId(this.context, formId);
    this.refreshInBackground(formId, SYNC_INTERVAL_MS - SYNC_COALESCE_MS);
  }

  onFormEvent(formId: string, message: string): void {
    hilog.info(LOG_DOMAIN, LOG_TAG, '收到卡片交互事件 %{public}s: %{public}s', formId, message);
    addFormId(this.context, formId);
    // 用户点击卡片底部刷新区时强制拉取最新数据（minAgeMs = 0）
    this.refreshInBackground(formId, 0);
  }

  onRemoveForm(formId: string): void {
    removeFormId(this.context, formId);
  }

  onAcquireFormState(_want: Want): formInfo.FormState {
    return formInfo.FormState.READY;
  }

  private extractFormId(want: Want): string {
    const params = want.parameters;
    if (params === undefined) {
      return '';
    }
    const rawId = params[formInfo.FormParam.IDENTITY_KEY];
    return typeof rawId === 'string' ? rawId : '';
  }

  private refreshInBackground(formId: string, minAgeMs: number): void {
    syncWithRelay(this.context, null, minAgeMs)
      .then(async () => {
        await scheduleNextCardRefresh(formId);
      })
      .catch((err: Object) => {
        hilog.warn(LOG_DOMAIN, LOG_TAG, '卡片后台同步异常: %{public}s', JSON.stringify(err));
      });
  }
}
