import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  ViewChild,
  output,
  signal,
  inject,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Observable } from 'rxjs';
import {
  DeletionPreviewDto,
  DeletionResult,
  StudioPartDto,
  StudioWorkDto,
} from '../../core/studio/studio.models';
import { StudioApiService } from '../../core/studio/studio-api.service';
import { canHardDeleteSubmit } from '../../core/studio/studio.utils';

export interface DeletionCompletedEvent {
  kind: 'soft' | 'hard';
  targetKind: 'work' | 'part';
  targetId: string;
  work?: StudioWorkDto;
  part?: StudioPartDto;
  result?: DeletionResult;
}

let dialogInstance = 0;

@Component({
  selector: 'app-deletion-dialogs',
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <dialog
      #softDialog
      class="deletion-dialog soft-dialog"
      [attr.aria-labelledby]="idPrefix + 'soft-title'"
      (close)="onDialogClose()"
    >
      <h2 [id]="idPrefix + 'soft-title'">Убрать «{{ preview()?.objectTitle || 'объект' }}»</h2>
      <p class="eyebrow">{{ targetKindLabel() }}</p>
      <p>
        Объект будет скрыт из каталога, поиска, чтения и RSS сразу, но его можно восстановить. Это
        не полное удаление.
      </p>
      @if (loading()) {
        <p role="status">Подготовка сводки…</p>
      }
      @if (preview(); as value) {
        <dl class="impact-list">
          <div>
            <dt>Главы</dt>
            <dd>{{ value.impact.chapters }}</dd>
          </div>
          <div>
            <dt>Версии</dt>
            <dd>{{ value.impact.versions }}</dd>
          </div>
          <div>
            <dt>Изображения</dt>
            <dd>{{ value.impact.images }}</dd>
          </div>
          <div>
            <dt>Комментарии</dt>
            <dd>{{ value.impact.comments }}</dd>
          </div>
          <div>
            <dt>Записи библиотеки</dt>
            <dd>{{ value.impact.libraryEntries }}</dd>
          </div>
        </dl>
        <div class="field">
          <label [for]="idPrefix + 'soft-reason'">Причина (необязательно)</label>
          <textarea
            [id]="idPrefix + 'soft-reason'"
            [ngModel]="reason()"
            (ngModelChange)="reason.set($event)"
          ></textarea>
        </div>
      }
      @if (error()) {
        <p class="alert-error" role="alert">{{ error() }}</p>
      }
      <div class="form-actions">
        <button class="btn" type="button" autofocus (click)="close(softDialog)">Отмена</button>
        <button
          class="btn btn-danger soft-confirm-btn"
          type="button"
          [disabled]="!preview() || loading() || submitting()"
          (click)="submitSoft()"
        >
          {{ submitting() ? 'Убираем…' : 'Убрать (скрыть)' }}
        </button>
      </div>
    </dialog>

    <dialog
      #hardStep1Dialog
      class="deletion-dialog hard-step1-dialog"
      [attr.aria-labelledby]="idPrefix + 'hard1-title'"
      (close)="onDialogClose()"
    >
      <h2 [id]="idPrefix + 'hard1-title'">
        Удалить полностью «{{ preview()?.objectTitle || 'объект' }}»? (шаг 1 из 2)
      </h2>
      <p class="eyebrow">{{ targetKindLabel() }}</p>
      <p class="alert-error">
        Действие необратимо. Будут удалены тексты версий и связанные данные; медиафайлы удаляются из
        хранилища только если не используются другими работами.
      </p>
      @if (loading()) {
        <p role="status">Подготовка сводки…</p>
      }
      @if (preview(); as value) {
        <dl class="impact-list">
          <div>
            <dt>Главы</dt>
            <dd>{{ value.impact.chapters }}</dd>
          </div>
          <div>
            <dt>Версии</dt>
            <dd>{{ value.impact.versions }}</dd>
          </div>
          <div>
            <dt>Изображения</dt>
            <dd>{{ value.impact.images }}</dd>
          </div>
          <div>
            <dt>Комментарии</dt>
            <dd>{{ value.impact.comments }}</dd>
          </div>
          <div>
            <dt>Записи библиотеки</dt>
            <dd>{{ value.impact.libraryEntries }}</dd>
          </div>
        </dl>
        @if (value.warnings.length) {
          <ul class="deletion-warnings">
            @for (warning of value.warnings; track $index) {
              <li>{{ warning }}</li>
            }
          </ul>
        }
      }
      @if (error()) {
        <p class="alert-error" role="alert">{{ error() }}</p>
      }
      <div class="form-actions">
        <button class="btn" type="button" autofocus (click)="close(hardStep1Dialog)">Отмена</button>
        <button
          class="btn btn-danger hard-continue-btn"
          type="button"
          [disabled]="!preview()?.confirmationToken || loading()"
          (click)="continueHard()"
        >
          Продолжить к подтверждению
        </button>
      </div>
    </dialog>

    <dialog
      #hardStep2Dialog
      class="deletion-dialog hard-step2-dialog"
      [attr.aria-labelledby]="idPrefix + 'hard2-title'"
      (close)="onDialogClose()"
    >
      <h2 [id]="idPrefix + 'hard2-title'">Окончательное подтверждение (шаг 2 из 2)</h2>
      @if (preview(); as value) {
        <p>
          Чтобы подтвердить необратимое удаление, введите точное название:
          <strong>{{ value.objectTitle }}</strong>
        </p>
        <div class="field">
          <label [for]="idPrefix + 'hard-title-input'">Точное название объекта</label>
          <input
            [id]="idPrefix + 'hard-title-input'"
            class="hard-title-input"
            type="text"
            autocomplete="off"
            [ngModel]="exactTitle()"
            (ngModelChange)="exactTitle.set($event)"
          />
        </div>
        @if (value.requiresReauthentication) {
          <p>Книга уже публиковалась — требуется повторная аутентификация.</p>
          <div class="field">
            <label [for]="idPrefix + 'hard-password-input'"
              >Пароль от вашего аккаунта для подтверждения</label
            >
            <input
              [id]="idPrefix + 'hard-password-input'"
              class="hard-password-input"
              type="password"
              autocomplete="current-password"
              [ngModel]="password()"
              (ngModelChange)="password.set($event)"
            />
          </div>
        }
      }
      @if (error()) {
        <p class="alert-error" role="alert">{{ error() }}</p>
        @if (lastErrorCode() === 'invalid_confirmation') {
          <button
            class="btn refresh-confirmation-btn"
            type="button"
            (click)="refreshConfirmation()"
          >
            Обновить код подтверждения
          </button>
        }
      }
      @if (!canSubmitHard()) {
        <p class="field-hint">Введите название точь-в-точь, включая регистр и знаки.</p>
      }
      <div class="form-actions">
        <button
          class="btn hard-back-btn"
          type="button"
          [disabled]="submitting()"
          (click)="backToHardPreview()"
        >
          Назад
        </button>
        <button
          class="btn"
          type="button"
          [disabled]="submitting()"
          (click)="close(hardStep2Dialog)"
        >
          Отмена
        </button>
        <button
          class="btn btn-danger hard-confirm-btn"
          type="button"
          [disabled]="!canSubmitHard() || submitting()"
          (click)="submitHard()"
        >
          {{ submitting() ? 'Удаляем…' : 'Удалить полностью безвозвратно' }}
        </button>
      </div>
    </dialog>
  `,
  styles: `
    .deletion-dialog {
      max-inline-size: 40rem;
    }
    .deletion-dialog::backdrop {
      overflow: hidden;
      overscroll-behavior: contain;
    }
    .deletion-dialog:modal {
      overscroll-behavior: contain;
    }
    .impact-list {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(min(100%, 9rem), 1fr));
      gap: 0.6rem;
      margin-block: 1rem;
    }
    .impact-list div {
      padding: 0.65rem;
      border: 1px solid var(--border);
      border-radius: var(--radius-small);
      background: var(--surface-muted);
    }
    .impact-list dt {
      color: var(--muted);
      font-size: 0.82rem;
    }
    .impact-list dd {
      margin: 0;
      font-size: 1.4rem;
      font-variant-numeric: tabular-nums;
      font-weight: 700;
    }
    .deletion-warnings {
      color: var(--error-text);
    }
    .deletion-dialog .field {
      max-inline-size: none;
      margin-block: 1rem;
    }
  `,
})
export class DeletionDialogsComponent {
  private readonly api = inject(StudioApiService);
  private targetKind: 'work' | 'part' = 'work';
  private targetId = '';
  private lastTrigger: HTMLElement | null = null;
  readonly completed = output<DeletionCompletedEvent>();
  readonly preview = signal<DeletionPreviewDto | null>(null);
  readonly loading = signal(false);
  readonly submitting = signal(false);
  readonly error = signal('');
  readonly lastErrorCode = signal('');
  readonly reason = signal('');
  readonly exactTitle = signal('');
  readonly password = signal('');
  protected readonly idPrefix = `deletion-${++dialogInstance}-`;

  @ViewChild('softDialog', { static: true }) private softDialog?: ElementRef<HTMLDialogElement>;
  @ViewChild('hardStep1Dialog', { static: true })
  private hardStep1Dialog?: ElementRef<HTMLDialogElement>;
  @ViewChild('hardStep2Dialog', { static: true })
  private hardStep2Dialog?: ElementRef<HTMLDialogElement>;

  open(
    targetKind: 'work' | 'part',
    targetId: string,
    mode: 'soft' | 'hard',
    trigger?: HTMLElement | null,
  ): void {
    this.targetKind = targetKind;
    this.targetId = targetId;
    this.lastTrigger = trigger ?? null;
    this.preview.set(null);
    this.error.set('');
    this.lastErrorCode.set('');
    this.reason.set('');
    this.clearSecrets();
    this.loading.set(true);
    this.show(mode === 'soft' ? this.softDialog : this.hardStep1Dialog);
    this.loadPreview(mode);
  }

  targetKindLabel(): string {
    return this.targetKind === 'work' ? 'Книга / произведение' : 'Глава';
  }

  canSubmitHard(): boolean {
    const preview = this.preview();
    return (
      preview?.confirmationToken !== null &&
      preview?.confirmationToken !== undefined &&
      canHardDeleteSubmit(
        this.exactTitle(),
        preview.objectTitle,
        preview.requiresReauthentication,
        this.password(),
      )
    );
  }

  continueHard(): void {
    if (!this.preview()?.confirmationToken) {
      return;
    }
    this.error.set('');
    this.close(this.hardStep1Dialog);
    this.show(this.hardStep2Dialog);
  }

  backToHardPreview(): void {
    this.clearSecrets();
    this.error.set('');
    this.close(this.hardStep2Dialog);
    this.show(this.hardStep1Dialog);
  }

  submitSoft(): void {
    if (!this.preview() || this.submitting()) {
      return;
    }
    this.submitting.set(true);
    this.error.set('');
    const reason = this.reason().trim() || null;
    const request: Observable<StudioWorkDto | StudioPartDto> =
      this.targetKind === 'work'
        ? this.api.softDeleteWork(this.targetId, reason)
        : this.api.softDeletePart(this.targetId, reason);
    request.subscribe({
      next: (value: StudioWorkDto | StudioPartDto) => {
        this.submitting.set(false);
        this.close(this.softDialog);
        this.completed.emit({
          kind: 'soft',
          targetKind: this.targetKind,
          targetId: this.targetId,
          ...(this.targetKind === 'work'
            ? { work: value as StudioWorkDto }
            : { part: value as StudioPartDto }),
        });
      },
      error: (error: HttpErrorResponse) => {
        this.submitting.set(false);
        this.error.set(
          this.errorMessage(error, 'Не удалось убрать объект. Проверьте права и статус модерации.'),
        );
      },
    });
  }

  submitHard(): void {
    const preview = this.preview();
    const confirmationToken = preview?.confirmationToken;
    if (!preview || !confirmationToken || !this.canSubmitHard() || this.submitting()) {
      return;
    }
    this.submitting.set(true);
    this.error.set('');
    this.lastErrorCode.set('');
    const requestBody = {
      confirmationToken,
      exactTitle: this.exactTitle(),
      password: preview.requiresReauthentication ? this.password() : null,
      reauthToken: null,
    };
    const request =
      this.targetKind === 'work'
        ? this.api.hardDeleteWork(this.targetId, requestBody)
        : this.api.hardDeletePart(this.targetId, requestBody);
    request.subscribe({
      next: (result) => {
        this.submitting.set(false);
        const targetKind = this.targetKind;
        const targetId = this.targetId;
        this.close(this.hardStep2Dialog);
        this.preview.set(null);
        this.clearSecrets();
        this.completed.emit({ kind: 'hard', targetKind, targetId, result });
      },
      error: (error: HttpErrorResponse) => {
        this.submitting.set(false);
        const code = typeof error.error?.code === 'string' ? error.error.code : '';
        this.lastErrorCode.set(code);
        if (error.status === 403) {
          this.password.set('');
        }
        const messages: Record<string, string> = {
          title_mismatch: 'Название не совпадает — проверьте регистр и знаки.',
          invalid_confirmation: 'Подтверждение устарело — обновите код или начните заново.',
          reauthentication_required: 'Неверный пароль или требуется повторная проверка.',
        };
        this.error.set(
          messages[code] ||
            this.errorMessage(error, 'Не удалось выполнить удаление. Объект не удалён.'),
        );
      },
    });
  }

  refreshConfirmation(): void {
    if (this.loading()) {
      return;
    }
    this.error.set('');
    this.lastErrorCode.set('');
    this.password.set('');
    this.loading.set(true);
    this.loadPreview('hard');
  }

  close(dialog?: ElementRef<HTMLDialogElement> | HTMLDialogElement): void {
    const element = dialog && 'nativeElement' in dialog ? dialog.nativeElement : dialog;
    if (!element?.open) {
      return;
    }
    if (typeof element.close === 'function') {
      element.close();
    } else {
      element.removeAttribute('open');
      this.onDialogClose();
    }
  }

  protected onDialogClose(): void {
    if (
      this.softDialog?.nativeElement.open ||
      this.hardStep1Dialog?.nativeElement.open ||
      this.hardStep2Dialog?.nativeElement.open
    ) {
      return;
    }
    this.password.set('');
    this.exactTitle.set('');
    if (this.lastTrigger?.isConnected) {
      this.lastTrigger.focus();
    }
  }

  private loadPreview(mode: 'soft' | 'hard'): void {
    this.api.deletionPreview(this.targetKind, this.targetId, mode).subscribe({
      next: (preview) => {
        this.preview.set(preview);
        this.loading.set(false);
      },
      error: (error: HttpErrorResponse) => {
        this.loading.set(false);
        this.error.set(this.errorMessage(error, 'Не удалось подготовить сводку удаления.'));
      },
    });
  }

  private show(dialog?: ElementRef<HTMLDialogElement>): void {
    const element = dialog?.nativeElement;
    if (!element || element.open) {
      return;
    }
    try {
      if (typeof element.showModal === 'function') {
        element.showModal();
      } else {
        element.setAttribute('open', '');
      }
    } catch {
      this.error.set('Не удалось открыть диалог. Закройте другой диалог и повторите.');
    }
  }

  private clearSecrets(): void {
    this.exactTitle.set('');
    this.password.set('');
  }

  private errorMessage(error: HttpErrorResponse, fallback: string): string {
    if (error.status === 403) {
      return typeof error.error?.detail === 'string'
        ? error.error.detail
        : 'У вас нет права удалять этот объект (возможно, он находится на модерации или вы не его автор).';
    }
    return typeof error.error?.detail === 'string' ? error.error.detail : fallback;
  }
}
