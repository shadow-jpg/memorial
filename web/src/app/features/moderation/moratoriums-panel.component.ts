import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  OnInit,
  ViewChild,
  computed,
  inject,
  signal,
} from '@angular/core';
import { ModerationApiService } from '../../core/moderation/moderation-api.service';
import {
  CreateMoratoriumRequest,
  MoratoriumDto,
  MoratoriumTargetType,
} from '../../core/moderation/moderation.models';
import { newOperationKey } from '../copyright/copyright-ui.utils';
import {
  moderationApiError,
  moratoriumHistoryLabel,
  moratoriumReasonLabel,
  moratoriumStatusLabel,
} from './moderation-ui.utils';

type ActionKind = 'lift' | 'extend' | 'reason' | null;

@Component({
  selector: 'app-moratoriums-panel',
  imports: [DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './moratoriums-panel.component.html',
  styleUrl: './moderation-panels.css',
})
export class MoratoriumsPanelComponent implements OnInit {
  private readonly api = inject(ModerationApiService);
  protected readonly items = signal<MoratoriumDto[]>([]);
  protected readonly activeOnly = signal(false);
  protected readonly filteredItems = computed(() => this.activeOnly()
    ? this.items().filter((item) => item.status === 'active')
    : this.items());
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly notice = signal('');
  protected readonly targetType = signal<MoratoriumTargetType>('work');
  protected readonly targetId = signal('');
  protected readonly reasonCode = signal('rights-claim');
  protected readonly reasonText = signal('');
  protected readonly internalNote = signal('');
  protected readonly durationSelection = signal('48');
  protected readonly createKey = signal(newOperationKey());
  protected readonly selectedItem = signal<MoratoriumDto | null>(null);
  protected readonly actionKind = signal<ActionKind>(null);
  protected readonly actionReasonText = signal('');
  protected readonly actionReasonCode = signal('rights-claim');
  protected readonly actionDuration = signal('48');
  protected readonly actionTitle = computed(() => this.actionKind() === 'lift'
    ? 'Снять мораторий'
    : this.actionKind() === 'extend' ? 'Продлить / изменить срок' : 'Изменить причину');
  protected readonly actionReasonLabel = computed(() => this.actionKind() === 'lift'
    ? 'Причина снятия'
    : this.actionKind() === 'extend' ? 'Причина продления' : 'Обоснование для автора');
  readonly moratoriumReasonLabel = moratoriumReasonLabel;
  readonly moratoriumStatusLabel = moratoriumStatusLabel;
  readonly moratoriumHistoryLabel = moratoriumHistoryLabel;

  @ViewChild('actionDialog') private actionDialog?: ElementRef<HTMLDialogElement>;

  ngOnInit(): void {
    this.loadItems();
  }

  protected loadItems(): void {
    this.loading.set(true);
    this.error.set('');
    this.api.listMoratoriums({ activeOnly: false }).subscribe({
      next: (items) => {
        this.items.set(items);
        this.loading.set(false);
      },
      error: (error: HttpErrorResponse) => {
        this.loading.set(false);
        this.error.set(moderationApiError(error, 'Не удалось загрузить моратории.'));
      },
    });
  }

  protected submitNewMoratorium(event: Event): void {
    event.preventDefault();
    if (this.busy()) return;
    if (!this.targetId().trim() || this.reasonText().trim().length < 5) {
      this.error.set('Укажите ID цели и обоснование не короче 5 символов.');
      return;
    }
    const indefinite = this.durationSelection() === 'indefinite';
    const body: CreateMoratoriumRequest = {
      targetType: this.targetType(),
      targetId: this.targetId().trim(),
      reasonCode: this.reasonCode(),
      reasonText: this.reasonText().trim(),
      internalNote: this.internalNote().trim() || null,
      durationHours: indefinite ? null : Number(this.durationSelection()),
      isIndefinite: indefinite,
    };
    this.busy.set(true);
    this.error.set('');
    this.api.createMoratorium(body, this.createKey()).subscribe({
      next: () => {
        this.busy.set(false);
        this.targetId.set('');
        this.reasonText.set('');
        this.internalNote.set('');
        this.durationSelection.set('48');
        this.createKey.set(newOperationKey());
        this.notice.set('Мораторий наложен — материал сразу скрыт из публичной выдачи, автор уведомлён.');
        this.loadItems();
      },
      error: (error: HttpErrorResponse) => {
        this.busy.set(false);
        this.error.set(moderationApiError(error, 'Не удалось наложить мораторий.'));
      },
    });
  }

  protected openAction(kind: Exclude<ActionKind, null>, item: MoratoriumDto): void {
    this.selectedItem.set(item);
    this.actionKind.set(kind);
    this.actionReasonText.set(kind === 'reason' ? item.reasonText : '');
    this.actionReasonCode.set(item.reasonCode);
    this.actionDuration.set('48');
    this.error.set('');
    this.actionDialog?.nativeElement.showModal();
  }

  protected closeActionDialog(dialog: HTMLDialogElement): void {
    dialog.close();
  }

  protected onDialogClosed(): void {
    this.selectedItem.set(null);
    this.actionKind.set(null);
    this.actionReasonText.set('');
  }

  protected submitAction(event: Event): void {
    event.preventDefault();
    const item = this.selectedItem();
    const kind = this.actionKind();
    const reason = this.actionReasonText().trim();
    if (!item || !kind || !reason || this.busy()) return;
    this.busy.set(true);
    const request = kind === 'lift'
      ? this.api.liftMoratorium(item.id, reason)
      : kind === 'extend'
        ? this.api.extendMoratorium(item.id, {
          durationHours: this.actionDuration() === 'indefinite' ? null : Number(this.actionDuration()),
          isIndefinite: this.actionDuration() === 'indefinite',
          reasonText: reason,
        })
        : this.api.updateMoratoriumReason(item.id, {
          reasonCode: this.actionReasonCode(),
          reasonText: reason,
        });
    request.subscribe({
      next: () => {
        this.busy.set(false);
        this.actionDialog?.nativeElement.close();
        this.notice.set('Изменение моратория сохранено.');
        this.loadItems();
      },
      error: (error: HttpErrorResponse) => {
        this.busy.set(false);
        this.error.set(moderationApiError(error, 'Не удалось изменить мораторий.'));
      },
    });
  }

  protected updateTargetType(event: Event): void { this.targetType.set((event.target as HTMLSelectElement).value as MoratoriumTargetType); }
  protected updateTargetId(event: Event): void { this.targetId.set((event.target as HTMLInputElement).value); }
  protected updateReasonCode(event: Event): void { this.reasonCode.set((event.target as HTMLSelectElement).value); }
  protected updateReasonText(event: Event): void { this.reasonText.set((event.target as HTMLTextAreaElement).value); }
  protected updateInternalNote(event: Event): void { this.internalNote.set((event.target as HTMLInputElement).value); }
  protected updateDuration(event: Event): void { this.durationSelection.set((event.target as HTMLSelectElement).value); }
  protected updateActiveOnly(event: Event): void { this.activeOnly.set((event.target as HTMLInputElement).checked); }
  protected updateActionReasonText(event: Event): void { this.actionReasonText.set((event.target as HTMLTextAreaElement).value); }
  protected updateActionReasonCode(event: Event): void { this.actionReasonCode.set((event.target as HTMLSelectElement).value); }
  protected updateActionDuration(event: Event): void { this.actionDuration.set((event.target as HTMLSelectElement).value); }
}
