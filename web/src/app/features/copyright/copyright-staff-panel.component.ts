import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  Input,
  OnInit,
  ViewChild,
  computed,
  inject,
  signal,
} from '@angular/core';
import { Observable } from 'rxjs';
import { CopyrightApiService } from '../../core/moderation/copyright-api.service';
import {
  CopyrightCaseStaffDto,
  RepeatAssessmentDto,
  StaffCaseContactsDto,
  StaffRestrictionRequest,
} from '../../core/moderation/copyright.models';
import {
  apiErrorMessage,
  caseStatusLabel,
  counterNoticeStatusLabel,
  newOperationKey,
  suggestedStepLabel,
  targetActionLabel,
} from './copyright-ui.utils';

type ActiveForm = 'workflow' | 'restriction' | 'counterNotice' | 'courtAction' |
  'clearCourtAction' | 'confirmInfringement' | 'abuse' | 'resolveAppeal' | null;

@Component({
  selector: 'app-copyright-staff-panel',
  imports: [DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './copyright-staff-panel.component.html',
  styleUrl: './copyright-staff-panel.component.css',
})
export class CopyrightStaffPanelComponent implements OnInit {
  @Input({ required: true }) caseNumber!: string;
  private readonly api = inject(CopyrightApiService);
  protected readonly staffCase = signal<CopyrightCaseStaffDto | null>(null);
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly lastError = signal('');
  protected readonly lastNotice = signal('');
  protected readonly contacts = signal<StaffCaseContactsDto | null>(null);
  protected readonly showContacts = signal(false);
  protected readonly activeForm = signal<ActiveForm>(null);
  protected readonly commandAction = signal('');
  protected readonly selectedTargetId = signal('');
  protected readonly selectedCounterNoticeId = signal('');
  protected readonly selectedAppealId = signal('');
  protected readonly selectedDecision = signal<'accepted' | 'rejected'>('accepted');
  protected readonly abuseFlagValue = signal(true);
  protected readonly noteDraft = signal('');
  protected readonly reasonDraft = signal('');
  protected readonly durationSelection = signal('48');
  protected readonly territoryDraft = signal('');
  protected readonly reviewByDraft = signal('');
  protected readonly referenceDraft = signal('');
  protected readonly userIdDraft = signal('');
  protected readonly assessmentUserId = signal('');
  protected readonly staffMessageDraft = signal('');
  protected readonly operationKey = signal(newOperationKey());
  protected readonly repeatAssessment = signal<RepeatAssessmentDto | null>(null);
  protected readonly snapshotTargetId = signal('');
  protected readonly snapshotText = signal('');
  protected readonly showNoteField = computed(() => {
    const form = this.activeForm();
    return form === 'workflow' || form === 'counterNotice' || form === 'resolveAppeal' || form === 'courtAction';
  });
  protected readonly showReasonField = computed(() => {
    const form = this.activeForm();
    return form === 'restriction' || form === 'clearCourtAction' || form === 'confirmInfringement' || form === 'abuse';
  });
  protected readonly activeFormTitle = computed(() => {
    const action = this.commandAction();
    const titles: Record<string, string> = {
      requestInformation: 'Запрос недостающих сведений', reject: 'Отклонение жалобы',
      notifyAuthor: 'Уведомление автора', close: 'Закрытие дела',
      temporaryDisable: 'Временное ограничение доступа', temporaryMoratorium: 'Наложение моратория',
      legalHold: 'Правовое удержание LegalHold', clearLegalHold: 'Снятие LegalHold',
      restoreTarget: 'Восстановление доступа', requestInfo: 'Запрос уточнения у автора',
      forward: 'Пересылка counter-notice заявителю', reportCourtAction: 'Судебное уведомление',
      courtAction: 'Регистрация судебного уведомления', clearCourtAction: 'Снятие судебного уведомления',
      confirmInfringement: 'Подтверждение нарушения', abuse: 'Проверка злоупотребления жалобами',
      resolveAppeal: 'Решение по апелляции',
    };
    if (this.activeForm() === 'counterNotice' && action === 'reject') return 'Отклонение counter-notice';
    if (this.activeForm() === 'resolveAppeal') {
      return this.selectedDecision() === 'accepted' ? 'Удовлетворить апелляцию и снять ограничения' : 'Отклонить апелляцию';
    }
    return titles[this.activeForm() === 'courtAction' || this.activeForm() === 'clearCourtAction' || this.activeForm() === 'confirmInfringement' || this.activeForm() === 'abuse'
      ? this.activeForm()!
      : action] ?? 'Действие специалиста';
  });
  protected readonly activeSubmitLabel = computed(() => this.lastError() ? 'Повторить с тем же ключом' : 'Выполнить действие');
  readonly caseStatusLabel = caseStatusLabel;
  readonly targetActionLabel = targetActionLabel;
  readonly counterNoticeStatusLabel = counterNoticeStatusLabel;
  readonly suggestedStepLabel = suggestedStepLabel;

  @ViewChild('actionFormTitle') private actionFormTitle?: ElementRef<HTMLElement>;

  ngOnInit(): void {
    this.loadStaffCase();
  }

  protected loadStaffCase(preserveError = false): void {
    if (!this.caseNumber) return;
    this.loading.set(true);
    if (!preserveError) this.lastError.set('');
    this.api.getStaffCaseByNumber(this.caseNumber).subscribe({
      next: (value) => {
        this.staffCase.set(value);
        this.loading.set(false);
      },
      error: (error: HttpErrorResponse) => {
        this.loading.set(false);
        this.lastError.set(error.status === 403
          ? 'Доступ к панели специалиста запрещён сервером.'
          : apiErrorMessage(error, 'Не удалось загрузить служебные сведения дела.'));
      },
    });
  }

  protected toggleContacts(): void {
    if (this.showContacts()) {
      this.showContacts.set(false);
      this.contacts.set(null);
      return;
    }
    const current = this.staffCase();
    if (!current) return;
    this.lastError.set('');
    this.api.getStaffCaseContacts(current.id).subscribe({
      next: (value) => {
        this.contacts.set(value);
        this.showContacts.set(true);
      },
      error: (error) => this.lastError.set(apiErrorMessage(error, 'Не удалось получить контакты.')),
    });
  }

  protected openWorkflow(action: 'requestInformation' | 'reject' | 'notifyAuthor' | 'close'): void {
    this.commandAction.set(action);
    this.openForm('workflow');
  }

  protected beginReview(): void {
    const current = this.staffCase();
    if (!current) return;
    this.runStaffCommand(() => this.api.staffWorkflow(current.id, {
      expectedVersion: current.version,
      action: 'beginReview',
      note: 'Взято в рассмотрение специалистом',
    }, this.operationKey()), 'Дело взято в рассмотрение.');
  }

  protected openRestriction(mode: StaffRestrictionRequest['mode']): void {
    this.commandAction.set(mode);
    this.openForm('restriction');
  }

  protected openCounterNotice(id: string, action: 'requestInfo' | 'forward' | 'reportCourtAction' | 'reject'): void {
    this.selectedCounterNoticeId.set(id);
    this.commandAction.set(action);
    this.openForm('counterNotice');
  }

  protected openResolveAppeal(id: string, decision: 'accepted' | 'rejected'): void {
    this.selectedAppealId.set(id);
    this.selectedDecision.set(decision);
    this.commandAction.set('resolveAppeal');
    this.openForm('resolveAppeal');
  }

  protected openAbuse(flag: boolean): void {
    this.abuseFlagValue.set(flag);
    this.commandAction.set('abuse');
    this.openForm('abuse');
  }

  protected openForm(form: Exclude<ActiveForm, null>): void {
    this.activeForm.set(form);
    if (form === 'courtAction') this.commandAction.set('courtAction');
    if (form === 'clearCourtAction') this.commandAction.set('clearCourtAction');
    if (form === 'confirmInfringement') this.commandAction.set('confirmInfringement');
    this.noteDraft.set('');
    this.reasonDraft.set('');
    this.durationSelection.set('48');
    this.territoryDraft.set('');
    this.reviewByDraft.set('');
    this.referenceDraft.set('');
    this.userIdDraft.set('');
    this.operationKey.set(newOperationKey());
    this.lastError.set('');
    this.lastNotice.set('');
    setTimeout(() => this.actionFormTitle?.nativeElement.focus());
  }

  protected closeActiveForm(): void {
    this.activeForm.set(null);
    this.lastError.set('');
  }

  protected submitActiveForm(event: Event): void {
    event.preventDefault();
    const current = this.staffCase();
    const form = this.activeForm();
    if (!current || !form || this.busy()) return;
    const version = current.version;
    const key = this.operationKey();
    const note = this.noteDraft().trim();
    const reason = this.reasonDraft().trim();
    if (form === 'workflow') {
      const action = this.commandAction() as 'requestInformation' | 'reject' | 'notifyAuthor' | 'close';
      if ((action === 'requestInformation' || action === 'reject') && !note) {
        this.lastError.set('Укажите обязательное пояснение для стороны.');
        return;
      }
      this.runStaffCommand(() => this.api.staffWorkflow(current.id, {
        expectedVersion: version, action, note,
      }, key), 'Процесс дела обновлён.');
      return;
    }
    if (form === 'restriction') {
      if (reason.length < 5) {
        this.lastError.set('Укажите основание не короче 5 символов.');
        return;
      }
      const mode = this.commandAction() as StaffRestrictionRequest['mode'];
      if (mode === 'legalHold' && !this.territoryDraft().trim()) {
        this.lastError.set('Территория действия LegalHold обязательна.');
        return;
      }
      const indefinite = this.durationSelection() === 'indefinite';
      const request: StaffRestrictionRequest = {
        expectedVersion: version,
        mode,
        reasonText: reason,
        caseTargetId: this.selectedTargetId() || null,
        durationHours: mode === 'temporaryMoratorium' && !indefinite ? Number(this.durationSelection()) : null,
        isIndefinite: mode === 'temporaryMoratorium' ? indefinite : null,
        territory: mode === 'legalHold' ? this.territoryDraft().trim() : null,
        legalBasis: mode === 'legalHold' ? reason : null,
        reviewBy: mode === 'legalHold' && this.reviewByDraft() ? `${this.reviewByDraft()}T00:00:00Z` : null,
      };
      this.runStaffCommand(() => this.api.staffRestriction(current.id, request, key), 'Ограничения дела обновлены.');
      return;
    }
    if (form === 'counterNotice') {
      const action = this.commandAction() as 'requestInfo' | 'forward' | 'reportCourtAction' | 'reject';
      if (action !== 'forward' && !note) {
        this.lastError.set('Укажите пояснение или реквизиты судебного уведомления.');
        return;
      }
      this.runStaffCommand(() => this.api.staffReviewCounterNotice(current.id, {
        expectedVersion: version,
        counterNoticeId: this.selectedCounterNoticeId(),
        action,
        note,
      }, key), 'Состояние counter-notice обновлено.');
      return;
    }
    if (form === 'courtAction') {
      if (!this.referenceDraft().trim()) {
        this.lastError.set('Укажите реквизиты судебного уведомления.');
        return;
      }
      this.runStaffCommand(() => this.api.staffAddCourtAction(current.id, {
        expectedVersion: version,
        reference: this.referenceDraft().trim(),
        notes: note || null,
      }, key), 'Судебное уведомление зарегистрировано.');
      return;
    }
    if (form === 'clearCourtAction') {
      if (!reason) {
        this.lastError.set('Укажите причину снятия судебного уведомления.');
        return;
      }
      this.runStaffCommand(() => this.api.staffClearCourtAction(current.id, {
        expectedVersion: version, reason,
      }, key), 'Судебное уведомление снято, история сохранена.');
      return;
    }
    if (form === 'confirmInfringement') {
      if (reason.length < 5) {
        this.lastError.set('Укажите основание подтверждённого нарушения.');
        return;
      }
      this.runStaffCommand(() => this.api.staffConfirmInfringement(current.id, {
        expectedVersion: version, reason, userId: this.userIdDraft().trim() || null,
      }, key), 'Решение специалиста зафиксировано.');
      return;
    }
    if (form === 'abuse') {
      if (!reason) {
        this.lastError.set('Укажите основание изменения отметки.');
        return;
      }
      this.runStaffCommand(() => this.api.staffFlagClaimantAbuse(current.id, {
        expectedVersion: version, flag: this.abuseFlagValue(), reason,
      }, key), 'Отметка дополнительной проверки обновлена.');
      return;
    }
    if (!note) {
      this.lastError.set('Укажите мотивировку решения по апелляции.');
      return;
    }
    this.runStaffCommand(() => this.api.staffResolveCaseAppeal(this.selectedAppealId(), {
      expectedVersion: version,
      decision: this.selectedDecision(),
      note,
    }, key), 'Решение по апелляции сохранено.');
  }

  protected updateNoteDraft(event: Event): void { this.noteDraft.set((event.target as HTMLTextAreaElement).value); }
  protected updateReasonDraft(event: Event): void { this.reasonDraft.set((event.target as HTMLTextAreaElement).value); }
  protected updateDuration(event: Event): void { this.durationSelection.set((event.target as HTMLSelectElement).value); }
  protected updateTerritory(event: Event): void { this.territoryDraft.set((event.target as HTMLInputElement).value); }
  protected updateReviewBy(event: Event): void { this.reviewByDraft.set((event.target as HTMLInputElement).value); }
  protected updateReference(event: Event): void { this.referenceDraft.set((event.target as HTMLInputElement).value); }
  protected updateUserId(event: Event): void { this.userIdDraft.set((event.target as HTMLInputElement).value); }
  protected updateAssessmentUserId(event: Event): void { this.assessmentUserId.set((event.target as HTMLInputElement).value); }
  protected updateStaffMessage(event: Event): void { this.staffMessageDraft.set((event.target as HTMLTextAreaElement).value); }
  protected updateSelectedTarget(event: Event): void { this.selectedTargetId.set((event.target as HTMLSelectElement).value); }

  protected noteFieldLabel(): string {
    if (this.activeForm() === 'resolveAppeal') return 'Мотивировка решения по апелляции (обязательно)';
    if (this.activeForm() === 'courtAction') return 'Дополнительные сведения (необязательно)';
    if (this.commandAction() === 'requestInformation') return 'Какие сведения/документы нужно уточнить (обязательно)';
    if (this.commandAction() === 'reportCourtAction') return 'Реквизиты судебного уведомления/дела (обязательно)';
    return 'Пояснение или мотивировка';
  }

  protected reasonFieldLabel(): string {
    if (this.activeForm() === 'restriction' && this.commandAction() === 'legalHold') return 'Основание и обоснование удержания (обязательно)';
    if (this.activeForm() === 'confirmInfringement') return 'Основание подтверждённого нарушения (обязательно)';
    return 'Причина и обоснование действия (обязательно)';
  }

  protected loadRepeatAssessment(): void {
    const userId = this.assessmentUserId().trim();
    if (!userId) {
      this.lastError.set('Укажите GUID пользователя для оценки.');
      return;
    }
    this.lastError.set('');
    this.api.staffGetRepeatAssessment(userId).subscribe({
      next: (value) => this.repeatAssessment.set(value),
      error: (error) => this.lastError.set(apiErrorMessage(error, 'Не удалось получить оценку.')),
    });
  }

  protected shareEvidence(evidenceId: string): void {
    if (this.busy()) return;
    this.busy.set(true);
    this.lastError.set('');
    this.api.staffShareEvidence(evidenceId).subscribe({
      next: () => {
        this.busy.set(false);
        this.lastNotice.set('Доказательство передано другой стороне.');
        this.loadStaffCase();
      },
      error: (error) => {
        this.busy.set(false);
        this.lastError.set(apiErrorMessage(error, 'Не удалось передать доказательство.'));
      },
    });
  }

  protected toggleSnapshot(targetId: string): void {
    if (this.snapshotTargetId() === targetId) {
      this.snapshotTargetId.set('');
      this.snapshotText.set('');
      return;
    }
    this.snapshotTargetId.set(targetId);
    this.snapshotText.set('Загружаем снимок…');
    this.api.staffGetTargetSnapshot(targetId).subscribe({
      next: (value) => this.snapshotText.set(value.contentSnapshot),
      error: (error) => {
        this.snapshotTargetId.set('');
        this.lastError.set(apiErrorMessage(error, 'Не удалось получить снимок.'));
      },
    });
  }

  protected postStaffMessage(): void {
    const current = this.staffCase();
    const body = this.staffMessageDraft().trim();
    if (!current || !body || this.busy()) return;
    this.busy.set(true);
    this.api.staffPostCaseMessage(current.id, body).subscribe({
      next: () => {
        this.busy.set(false);
        this.staffMessageDraft.set('');
        this.lastNotice.set('Сообщение специалиста опубликовано.');
        this.loadStaffCase();
      },
      error: (error) => {
        this.busy.set(false);
        this.lastError.set(apiErrorMessage(error, 'Не удалось опубликовать сообщение.'));
      },
    });
  }

  protected appealStatusLabel(status: string): string {
    return status === 'pending' ? 'Ожидает рассмотрения' : status === 'accepted' ? 'Удовлетворена' : 'Отклонена';
  }

  protected evidenceSideLabel(side: string): string {
    return side === 'claimant' ? 'заявитель' : side === 'author' ? 'автор' : 'специалист';
  }

  private runStaffCommand(
    execute: () => Observable<CopyrightCaseStaffDto>,
    successMessage: string,
  ): void {
    if (this.busy()) return;
    this.busy.set(true);
    this.lastError.set('');
    this.lastNotice.set('');
    execute().subscribe({
      next: (value) => {
        this.busy.set(false);
        this.staffCase.set(value);
        this.activeForm.set(null);
        this.operationKey.set(newOperationKey());
        this.lastNotice.set(successMessage);
      },
      error: (error: HttpErrorResponse) => {
        this.busy.set(false);
        const code = error.error?.code;
        if (error.status === 409 && code === 'version_conflict') {
          this.lastError.set('Дело уже изменено другим специалистом (конфликт версий). Мы загрузили свежую версию — проверьте данные и повторите действие.');
          this.loadStaffCase(true);
          return;
        }
        if (error.status === 409 && code === 'different_reviewer_required') {
          this.lastError.set('Апелляцию должен рассматривать другой специалист по правам — вы являетесь автором первоначального решения.');
          return;
        }
        this.lastError.set(apiErrorMessage(error, 'Не удалось выполнить действие специалиста.'));
      },
    });
  }
}
