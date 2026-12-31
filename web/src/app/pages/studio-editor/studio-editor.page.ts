import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  DOCUMENT,
  DestroyRef,
  ViewChild,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
  FormControl,
  FormGroup,
  FormsModule,
  ReactiveFormsModule,
  Validators,
} from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { distinctUntilChanged, firstValueFrom, map } from 'rxjs';
import { AuthService } from '../../core/auth/auth.service';
import { SeoService } from '../../core/seo/seo.service';
import {
  AccessModelStr,
  BlockTypeStr,
  MediaAssetDto,
  StudioBlockDto,
  StudioPartDto,
  StudioVersionDto,
  StudioVersionSummaryDto,
  StudioWorkDto,
  WorkTypeStr,
} from '../../core/studio/studio.models';
import { StudioApiService } from '../../core/studio/studio-api.service';
import {
  canUserDeleteInUi,
  createEmptyBlock,
  partStatusLabel,
  workStatusLabel,
  workTypeLabel,
} from '../../core/studio/studio.utils';
import { BlockViewComponent } from '../../shared/blocks/block-view.component';
import {
  DeletionCompletedEvent,
  DeletionDialogsComponent,
} from '../../shared/deletion/deletion-dialogs.component';

interface LocalDraftBackup {
  savedAt: string;
  blocks: StudioBlockDto[];
}

interface WorkMetadataForm {
  title: FormControl<string>;
  type: FormControl<WorkTypeStr>;
  annotation: FormControl<string>;
  tags: FormControl<string>;
  publicationYear: FormControl<number | null>;
  isbn: FormControl<string | null>;
  accessModel: FormControl<AccessModelStr>;
  restrictCopying: FormControl<boolean>;
  isCompleted: FormControl<boolean>;
}

@Component({
  selector: 'app-studio-editor-page',
  imports: [
    RouterLink,
    DatePipe,
    FormsModule,
    ReactiveFormsModule,
    BlockViewComponent,
    DeletionDialogsComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './studio-editor.page.html',
  styleUrl: './studio-editor.page.css',
})
export class StudioEditorPageComponent {
  private readonly api = inject(StudioApiService);
  private readonly auth = inject(AuthService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly seo = inject(SeoService);
  private readonly document = inject(DOCUMENT);
  private saveTimer: ReturnType<typeof setTimeout> | null = null;
  private savingPromise: Promise<boolean> | null = null;
  private saveQueued = false;
  private editRevision = 0;
  private lastRemoved: { block: StudioBlockDto; index: number } | null = null;
  private readonly onVisibilityChange = () => {
    if (this.document.hidden && this.isDirty()) {
      this.writeLocalBackup();
      void this.saveDraftNow();
    }
  };

  readonly workId = signal<string | null>(null);
  readonly work = signal<StudioWorkDto | null>(null);
  readonly parts = signal<StudioPartDto[]>([]);
  readonly selectedPartId = signal<string | null>(null);
  readonly blocks = signal<StudioBlockDto[]>([]);
  readonly versions = signal<StudioVersionSummaryDto[]>([]);
  readonly draftVersion = signal<StudioVersionDto | null>(null);
  readonly loading = signal(false);
  readonly partLoading = signal(false);
  readonly loadErrorKind = signal<'forbidden' | 'not-found' | 'unavailable' | null>(null);
  readonly partError = signal('');
  readonly status = signal('');
  readonly actionError = signal('');
  readonly isDirty = signal(false);
  readonly isSaving = signal(false);
  readonly lastSavedAt = signal<Date | null>(null);
  readonly saveError = signal('');
  readonly changeSummary = signal('');
  readonly newPartTitle = signal('Часть 1');
  readonly newPartPreview = signal(false);
  readonly partTitle = signal('');
  readonly partPreview = signal(false);
  readonly rightsConfirmed = signal(false);
  readonly reviewError = signal('');
  readonly emailConfirmationRequired = signal(false);
  readonly editorMode = signal<'editor' | 'preview'>('editor');
  readonly imagePickerOpen = signal(false);
  readonly imageMode = signal<'upload' | 'external'>('upload');
  readonly imageFile = signal<File | null>(null);
  readonly imageAlt = signal('');
  readonly imageCaption = signal('');
  readonly imageSource = signal('');
  readonly imageRights = signal('');
  readonly imagePrivate = signal(true);
  readonly externalUrl = signal('');
  readonly imageStatus = signal('');
  readonly imageError = signal('');
  readonly imageBusy = signal(false);
  readonly imageErrors = signal<ReadonlySet<string>>(new Set());
  readonly localBackup = signal<LocalDraftBackup | null>(null);
  readonly activeParts = computed(() => this.parts().filter((part) => part.deletedAt === null));
  readonly deletedParts = computed(() => this.parts().filter((part) => part.deletedAt !== null));
  readonly selectedPart = computed(
    () => this.parts().find((part) => part.id === this.selectedPartId()) ?? null,
  );
  readonly canUndoBlockRemoval = signal(false);
  readonly workStatusLabel = workStatusLabel;
  readonly partStatusLabel = partStatusLabel;
  readonly workTypeLabel = workTypeLabel;
  readonly workForm = new FormGroup<WorkMetadataForm>({
    title: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(300)],
    }),
    type: new FormControl<WorkTypeStr>('poem', { nonNullable: true }),
    annotation: new FormControl('', { nonNullable: true }),
    tags: new FormControl('', { nonNullable: true }),
    publicationYear: new FormControl<number | null>(null),
    isbn: new FormControl<string | null>(null),
    accessModel: new FormControl<AccessModelStr>('free', { nonNullable: true }),
    restrictCopying: new FormControl(false, { nonNullable: true }),
    isCompleted: new FormControl(false, { nonNullable: true }),
  });

  @ViewChild('deletionDialogs') private deletionDialogs?: DeletionDialogsComponent;

  constructor() {
    this.seo.setMeta({
      title: 'Редактор произведения',
      description: 'Приватный редактор произведения, глав, черновиков и версий.',
      canonicalUrl: this.seo.absoluteUrl('/studio'),
      robots: 'noindex, nofollow',
    });
    this.workForm.controls.accessModel.valueChanges
      .pipe(takeUntilDestroyed())
      .subscribe((access) => this.updateRestrictCopying(access));
    this.updateRestrictCopying(this.workForm.controls.accessModel.value);
    this.route.paramMap
      .pipe(
        map((params) => params.get('workId')),
        distinctUntilChanged(),
        takeUntilDestroyed(),
      )
      .subscribe((workId) => {
        if (workId && workId !== this.workId()) {
          this.loadWork(workId);
        } else if (!workId && this.workId() !== null) {
          this.resetToNewWork();
        }
      });
    this.document.addEventListener('visibilitychange', this.onVisibilityChange);
    inject(DestroyRef).onDestroy(() => {
      if (this.saveTimer) {
        clearTimeout(this.saveTimer);
      }
      this.document.removeEventListener('visibilitychange', this.onVisibilityChange);
      if (this.isDirty()) {
        this.writeLocalBackup();
      }
    });
  }

  createWork(): void {
    if (this.workForm.invalid || this.loading()) {
      return;
    }
    this.actionError.set('');
    this.status.set('');
    this.loading.set(true);
    const value = this.workForm.getRawValue();
    this.api
      .createWork({
        title: value.title.trim(),
        type: value.type,
        annotation: value.annotation,
        tags: this.tagsFromInput(value.tags),
        isbn: value.isbn || null,
        publicationYear: value.publicationYear,
        accessModel: value.accessModel,
        restrictCopying: value.accessModel === 'paid' && value.restrictCopying,
        isMemorial: false,
      })
      .subscribe({
        next: (created) => {
          this.loading.set(false);
          this.status.set('Черновик создан. Добавьте первую часть и текст.');
          void this.router.navigate(['/studio/edit', created.id], { replaceUrl: true });
          this.loadWork(created.id);
        },
        error: (error: HttpErrorResponse) => {
          this.loading.set(false);
          this.actionError.set(this.errorMessage(error, 'Не удалось создать черновик.'));
        },
      });
  }

  saveMetadata(): void {
    const work = this.work();
    if (!work || this.workForm.invalid || this.loading()) {
      return;
    }
    this.loading.set(true);
    this.actionError.set('');
    const value = this.workForm.getRawValue();
    this.api
      .updateWork(work.id, {
        title: value.title.trim(),
        type: value.type,
        annotation: value.annotation,
        tags: this.tagsFromInput(value.tags),
        isbn: value.isbn || null,
        publicationYear: value.publicationYear,
        isCompleted: value.isCompleted,
        accessModel: value.accessModel,
        restrictCopying: value.accessModel === 'paid' && value.restrictCopying,
      })
      .subscribe({
        next: (updated) => {
          this.work.set(updated);
          this.loading.set(false);
          this.status.set('Метаданные сохранены.');
        },
        error: (error: HttpErrorResponse) => {
          this.loading.set(false);
          this.actionError.set(
            error.status === 409
              ? 'Этот адрес уже занят или метаданные конфликтуют с текущим состоянием.'
              : this.errorMessage(error, 'Не удалось сохранить метаданные.'),
          );
        },
      });
  }

  loadWork(workId: string): void {
    this.workId.set(workId);
    this.loading.set(true);
    this.loadErrorKind.set(null);
    this.actionError.set('');
    this.api.getWork(workId).subscribe({
      next: ({ work, parts }) => {
        this.work.set(work);
        this.parts.set(parts);
        this.patchWorkForm(work);
        this.loading.set(false);
        const selected = parts.find((part) => part.id === this.selectedPartId());
        const next = selected ?? parts.find((part) => part.deletedAt === null) ?? parts[0] ?? null;
        this.newPartTitle.set(
          `Часть ${parts.filter((part) => part.deletedAt === null).length + 1}`,
        );
        if (next) {
          if (next.id !== this.selectedPartId() || this.blocks().length === 0) {
            this.selectedPartId.set(next.id);
            this.loadPart(next.id);
          }
        } else {
          this.selectedPartId.set(null);
          this.clearPartEditor();
        }
      },
      error: (error: HttpErrorResponse) => {
        this.loading.set(false);
        this.loadErrorKind.set(
          error.status === 403 ? 'forbidden' : error.status === 404 ? 'not-found' : 'unavailable',
        );
        this.work.set(null);
        this.parts.set([]);
        this.clearPartEditor();
      },
    });
  }

  async selectPart(partId: string): Promise<void> {
    if (partId === this.selectedPartId() || this.partLoading()) {
      return;
    }
    if (this.isDirty()) {
      const saved = await this.saveDraftNow();
      if (!saved) {
        this.actionError.set(
          'Сначала сохраните текущую главу: переход отменён, текст остался в редакторе.',
        );
        return;
      }
    }
    this.actionError.set('');
    this.selectedPartId.set(partId);
    this.loadPart(partId);
  }

  loadPart(partId: string): void {
    this.clearAutosaveTimer();
    this.partLoading.set(true);
    this.partError.set('');
    this.localBackup.set(null);
    this.api.getPart(partId).subscribe({
      next: ({ part, draft, published, versions }) => {
        if (this.selectedPartId() !== partId) {
          return;
        }
        this.parts.update((parts) => parts.map((item) => (item.id === part.id ? part : item)));
        this.partTitle.set(part.title);
        this.partPreview.set(part.isPreview);
        this.versions.set(versions);
        this.draftVersion.set(draft);
        const source = draft?.blocks ?? published?.blocks;
        this.blocks.set(source?.map((block) => ({ ...block })) ?? [createEmptyBlock('text')]);
        this.isDirty.set(false);
        this.saveError.set('');
        this.lastSavedAt.set(draft ? new Date(draft.createdAt) : null);
        this.partLoading.set(false);
        this.readLocalBackup(partId, draft?.createdAt ?? published?.createdAt ?? null);
      },
      error: (error: HttpErrorResponse) => {
        this.partLoading.set(false);
        if (error.status === 403) {
          this.loadErrorKind.set('forbidden');
          this.work.set(null);
          this.parts.set([]);
          this.clearPartEditor();
          return;
        }
        this.partError.set(this.errorMessage(error, 'Не удалось загрузить часть.'));
        this.blocks.set([]);
      },
    });
  }

  addPart(): void {
    const work = this.work();
    const title = this.newPartTitle().trim();
    if (!work || !title || this.loading()) {
      return;
    }
    this.loading.set(true);
    this.api.createPart(work.id, title, this.newPartPreview()).subscribe({
      next: (part) => {
        this.loading.set(false);
        this.parts.update((parts) => [...parts, part]);
        this.newPartTitle.set(`Часть ${this.activeParts().length + 1}`);
        this.newPartPreview.set(false);
        this.selectedPartId.set(part.id);
        this.loadPart(part.id);
        this.status.set('Часть добавлена.');
      },
      error: (error: HttpErrorResponse) => {
        this.loading.set(false);
        this.actionError.set(this.errorMessage(error, 'Не удалось добавить часть.'));
      },
    });
  }

  savePartDetails(): void {
    const part = this.selectedPart();
    if (!part || !this.partTitle().trim()) {
      return;
    }
    this.api
      .updatePart(part.id, { title: this.partTitle().trim(), isPreview: this.partPreview() })
      .subscribe({
        next: (updated) => {
          this.parts.update((parts) =>
            parts.map((item) => (item.id === updated.id ? updated : item)),
          );
          this.partTitle.set(updated.title);
          this.status.set('Название и настройки части сохранены.');
        },
        error: (error: HttpErrorResponse) => {
          this.actionError.set(this.errorMessage(error, 'Не удалось сохранить настройки части.'));
        },
      });
  }

  movePart(part: StudioPartDto, direction: 'up' | 'down'): void {
    this.api.movePart(part.id, direction).subscribe({
      next: (active) => {
        const deleted = this.parts().filter((part) => part.deletedAt !== null);
        this.parts.set([...active, ...deleted]);
      },
      error: (error: HttpErrorResponse) => {
        this.actionError.set(this.errorMessage(error, 'Не удалось изменить порядок частей.'));
      },
    });
  }

  addBlock(type: BlockTypeStr): void {
    if (type === 'image') {
      this.imagePickerOpen.set(true);
      return;
    }
    this.blocks.update((blocks) => [...blocks, createEmptyBlock(type)]);
    this.markDirty();
  }

  onBlockTextChange(blockId: string, text: string): void {
    this.updateBlock(blockId, { text });
  }

  updateBlock(blockId: string, patch: Partial<StudioBlockDto>): void {
    this.blocks.update((blocks) =>
      blocks.map((block) => (block.blockId === blockId ? { ...block, ...patch } : block)),
    );
    this.markDirty();
  }

  moveBlock(index: number, direction: 'up' | 'down'): void {
    const target = direction === 'up' ? index - 1 : index + 1;
    const current = this.blocks();
    if (target < 0 || target >= current.length) {
      return;
    }
    const reordered = current.map((block) => ({ ...block }));
    [reordered[index], reordered[target]] = [reordered[target], reordered[index]];
    this.blocks.set(reordered);
    this.markDirty();
  }

  removeBlock(index: number): void {
    const block = this.blocks()[index];
    if (!block) {
      return;
    }
    this.lastRemoved = { block: { ...block }, index };
    this.canUndoBlockRemoval.set(true);
    this.blocks.update((blocks) => blocks.filter((_, itemIndex) => itemIndex !== index));
    this.markDirty();
  }

  restoreRemovedBlock(): void {
    const removed = this.lastRemoved;
    if (!removed || this.blocks().some((block) => block.blockId === removed.block.blockId)) {
      return;
    }
    this.blocks.update((blocks) => {
      const restored = [...blocks];
      restored.splice(Math.min(removed.index, restored.length), 0, { ...removed.block });
      return restored;
    });
    this.lastRemoved = null;
    this.canUndoBlockRemoval.set(false);
    this.markDirty();
  }

  markDirty(): void {
    this.editRevision += 1;
    this.isDirty.set(true);
    this.saveError.set('');
    this.writeLocalBackup();
    this.clearAutosaveTimer();
    this.saveTimer = setTimeout(() => {
      this.saveTimer = null;
      void this.saveDraftNow();
    }, 2500);
  }

  async saveDraftNow(): Promise<boolean> {
    if (this.savingPromise) {
      this.saveQueued = true;
      return this.savingPromise;
    }
    const part = this.selectedPart();
    if (!part || part.deletedAt !== null || this.partError()) {
      return false;
    }
    if (!this.isDirty() && this.draftVersion()) {
      return true;
    }
    this.clearAutosaveTimer();
    const promise = this.performSaveLoop(part.id);
    this.savingPromise = promise;
    try {
      return await promise;
    } finally {
      this.savingPromise = null;
    }
  }

  restoreVersion(versionId: string): void {
    const part = this.selectedPart();
    if (!part) {
      return;
    }
    this.actionError.set('');
    this.api.restoreVersion(part.id, versionId).subscribe({
      next: (version) => {
        this.blocks.set(version.blocks.map((block) => ({ ...block })));
        this.draftVersion.set(version);
        this.versions.update((versions) => [
          {
            id: version.id,
            versionNumber: version.versionNumber,
            createdAt: version.createdAt,
            changeSummary: version.changeSummary,
            isCurrentPublished: version.isCurrentPublished,
            isDraft: version.isDraft,
          },
          ...versions,
        ]);
        this.isDirty.set(false);
        this.lastSavedAt.set(new Date());
        this.removeLocalBackup();
        this.status.set(
          `Версия ${version.versionNumber} загружена в черновик. Отправьте работу на модерацию, чтобы обновить публичный текст.`,
        );
      },
      error: (error: HttpErrorResponse) => {
        this.actionError.set(
          this.errorMessage(error, 'Не удалось восстановить версию в черновик.'),
        );
      },
    });
  }

  submitReview(): void {
    const work = this.work();
    if (!work || !this.rightsConfirmed()) {
      return;
    }
    this.reviewError.set('');
    this.emailConfirmationRequired.set(false);
    this.api.submitReview(work.id, { rightsConfirmed: true }).subscribe({
      next: (updated) => {
        this.work.set(updated);
        this.rightsConfirmed.set(false);
        this.status.set(
          'Отправлено на модерацию. Публично старая версия (если была) не меняется до одобрения.',
        );
      },
      error: (error: HttpErrorResponse) => {
        if (error.status === 403 && error.error?.code === 'email_not_confirmed') {
          this.emailConfirmationRequired.set(true);
          this.reviewError.set(
            'Подтвердите email перед публикацией — проверьте почту или отправьте письмо повторно на странице входа.',
          );
        } else {
          this.reviewError.set(
            this.errorMessage(error, 'Не удалось отправить произведение на модерацию.'),
          );
        }
      },
    });
  }

  canDeleteWork(): boolean {
    const work = this.work();
    return work
      ? canUserDeleteInUi(this.auth.account()?.roles ?? [], work, this.auth.account()?.userId)
      : false;
  }

  openDeletion(
    targetKind: 'work' | 'part',
    targetId: string,
    mode: 'soft' | 'hard',
    trigger: HTMLElement,
  ): void {
    this.status.set('');
    this.actionError.set('');
    this.deletionDialogs?.open(targetKind, targetId, mode, trigger);
  }

  onDeletionCompleted(event: DeletionCompletedEvent): void {
    if (event.targetKind === 'work') {
      if (event.kind === 'hard') {
        void this.router.navigate(['/studio']);
        return;
      }
      if (event.work) {
        this.work.set(event.work);
      }
      this.status.set('Произведение убрано из публичного доступа — его можно восстановить.');
      return;
    }
    this.selectedPartId.set(null);
    this.clearPartEditor();
    this.status.set(
      event.kind === 'soft'
        ? 'Глава убрана и скрыта из публичного оглавления.'
        : 'Глава удалена полностью.',
    );
    if (this.workId()) {
      this.loadWork(this.workId()!);
    }
  }

  restoreWork(): void {
    const work = this.work();
    if (!work) {
      return;
    }
    this.api.restoreWork(work.id).subscribe({
      next: (restored) => {
        this.work.set(restored);
        this.status.set('Произведение восстановлено.');
      },
      error: (error: HttpErrorResponse) =>
        this.actionError.set(this.errorMessage(error, 'Не удалось восстановить произведение.')),
    });
  }

  restorePart(partId = this.selectedPartId()): void {
    if (!partId) {
      return;
    }
    this.api.restorePart(partId).subscribe({
      next: () => {
        this.selectedPartId.set(null);
        this.status.set('Глава восстановлена.');
        if (this.workId()) {
          this.loadWork(this.workId()!);
        }
      },
      error: (error: HttpErrorResponse) =>
        this.actionError.set(this.errorMessage(error, 'Не удалось восстановить главу.')),
    });
  }

  onImageFileChange(event: Event): void {
    const input = event.target as HTMLInputElement;
    this.imageFile.set(input.files?.[0] ?? null);
    this.imageError.set('');
  }

  addImageFromPicker(): void {
    if (this.imageMode() === 'upload') {
      this.uploadImage();
    } else {
      this.addExternalImage();
    }
  }

  uploadImage(): void {
    const file = this.imageFile();
    if (!file || this.imageBusy()) {
      this.imageError.set('Выберите файл изображения.');
      return;
    }
    if (!['image/jpeg', 'image/png', 'image/webp'].includes(file.type)) {
      this.imageError.set('Разрешены только JPEG, PNG и WebP. SVG не принимается.');
      return;
    }
    if (!this.imageAlt().trim() || !this.imageRights().trim()) {
      this.imageError.set('Заполните alt-текст и права на изображение.');
      return;
    }
    this.imageBusy.set(true);
    this.imageError.set('');
    this.imageStatus.set('Получаем ссылку для безопасной загрузки…');
    this.api
      .requestUploadTicket({
        fileName: file.name,
        contentType: file.type,
        sizeBytes: file.size,
        alt: this.imageAlt().trim(),
        caption: this.imageCaption(),
        source: this.imageSource(),
        rights: this.imageRights().trim(),
        isPrivate: this.imagePrivate(),
      })
      .subscribe({
        next: (ticket) => {
          this.imageStatus.set('Передаём файл в хранилище…');
          this.api.uploadImageToStorage(ticket, file).subscribe({
            next: () => {
              this.imageStatus.set('Проверяем изображение и очищаем метаданные…');
              this.api.completeMedia(ticket.asset.id).subscribe({
                next: (asset) => this.finishImage(asset),
                error: (error: HttpErrorResponse) => this.handleImageError(error),
              });
            },
            error: (error: HttpErrorResponse) => this.handleImageError(error),
          });
        },
        error: (error: HttpErrorResponse) => this.handleImageError(error),
      });
  }

  addExternalImage(): void {
    if (!this.externalUrl().trim().toLowerCase().startsWith('https://')) {
      this.imageError.set('Введите публичную ссылку, начинающуюся с https://.');
      return;
    }
    if (!this.imageAlt().trim() || !this.imageRights().trim()) {
      this.imageError.set('Заполните alt-текст и права на изображение.');
      return;
    }
    this.imageBusy.set(true);
    this.imageError.set('');
    this.imageStatus.set('Проверяем внешнюю ссылку…');
    this.api
      .createExternalMedia({
        externalUrl: this.externalUrl().trim(),
        alt: this.imageAlt().trim(),
        caption: this.imageCaption(),
        source: this.imageSource(),
        rights: this.imageRights().trim(),
      })
      .subscribe({
        next: (asset) => this.finishImage(asset),
        error: (error: HttpErrorResponse) => this.handleImageError(error),
      });
  }

  safeImageUrl(block: StudioBlockDto): string | null {
    const url = block.imageUrl;
    return url && (url.startsWith('https://') || url.startsWith('/')) ? url : null;
  }

  markBlockImageError(blockId: string): void {
    this.imageErrors.update((errors) => new Set(errors).add(blockId));
  }

  restoreLocalBackup(): void {
    const backup = this.localBackup();
    if (!backup) {
      return;
    }
    this.blocks.set(backup.blocks.map((block) => ({ ...block })));
    this.localBackup.set(null);
    this.status.set('Локальная копия восстановлена в редактор. Сохраните черновик на сервере.');
    this.markDirty();
  }

  private async performSaveLoop(partId: string): Promise<boolean> {
    let success = true;
    do {
      this.saveQueued = false;
      const missingAlt = this.blocks().some(
        (block) => block.type === 'image' && !block.alt?.trim(),
      );
      if (missingAlt) {
        this.saveError.set(
          'Заполните alt-текст у всех изображений для сохранения. Остальной текст остался в редакторе и локальной копии.',
        );
        this.writeLocalBackup();
        return false;
      }
      const missingRights = this.blocks().some(
        (block) => block.type === 'image' && !block.rights?.trim(),
      );
      if (missingRights) {
        this.saveError.set('Укажите права у всех изображений для сохранения.');
        this.writeLocalBackup();
        return false;
      }
      const snapshot = this.blocks().map((block) => ({ ...block }));
      const snapshotRevision = this.editRevision;
      this.isSaving.set(true);
      this.saveError.set('');
      try {
        const version = await firstValueFrom(
          this.api.saveDraft(partId, snapshot, this.changeSummary()),
        );
        if (this.selectedPartId() !== partId) {
          return false;
        }
        this.draftVersion.set(version);
        this.lastSavedAt.set(new Date());
        if (this.editRevision !== snapshotRevision) {
          this.saveQueued = true;
          this.isDirty.set(true);
        } else {
          this.blocks.set(version.blocks.map((block) => ({ ...block })));
          this.isDirty.set(false);
          this.removeLocalBackup();
        }
      } catch (error) {
        success = false;
        this.isDirty.set(true);
        this.saveError.set(
          this.errorMessage(
            error as HttpErrorResponse,
            'Не удалось сохранить черновик. Текст сохранён в локальной копии браузера.',
          ),
        );
        this.writeLocalBackup();
      } finally {
        this.isSaving.set(false);
      }
      if (!success) {
        break;
      }
    } while (this.saveQueued);
    return success;
  }

  private finishImage(asset: MediaAssetDto): void {
    const block = createEmptyBlock('image');
    block.mediaAssetId = asset.id;
    block.imageUrl = asset.url;
    block.alt = asset.alt || this.imageAlt().trim();
    block.caption = asset.caption || this.imageCaption() || null;
    block.source = asset.source || this.imageSource() || null;
    block.rights = asset.rights || this.imageRights().trim();
    block.width = asset.width;
    block.height = asset.height;
    block.isExternal = asset.isExternal;
    this.blocks.update((blocks) => [...blocks, block]);
    this.imageBusy.set(false);
    this.imageStatus.set('Изображение добавлено в черновик.');
    this.imagePickerOpen.set(false);
    this.imageFile.set(null);
    this.externalUrl.set('');
    this.markDirty();
  }

  private handleImageError(error: HttpErrorResponse): void {
    this.imageBusy.set(false);
    this.imageStatus.set('');
    this.imageError.set(
      error.status === 503 || error.error?.code === 'media_storage_unavailable'
        ? 'Хранилище изображений сейчас не подключено в этой среде — вы можете добавить изображение по внешней HTTPS-ссылке.'
        : this.errorMessage(error, 'Не удалось добавить изображение. Файл или ссылка не приняты.'),
    );
  }

  private patchWorkForm(work: StudioWorkDto): void {
    this.workForm.patchValue({
      title: work.title,
      type: work.type,
      annotation: work.annotation,
      tags: work.tags.join(', '),
      publicationYear: work.publicationYear,
      isbn: work.isbn,
      accessModel: work.accessModel,
      restrictCopying: work.restrictCopying,
      isCompleted: work.isCompleted,
    });
  }

  private updateRestrictCopying(access: AccessModelStr): void {
    const control = this.workForm.controls.restrictCopying;
    if (access === 'paid') {
      control.enable({ emitEvent: false });
    } else {
      control.setValue(false);
      control.disable({ emitEvent: false });
    }
  }

  private resetToNewWork(): void {
    this.workId.set(null);
    this.work.set(null);
    this.parts.set([]);
    this.selectedPartId.set(null);
    this.clearPartEditor();
    this.loadErrorKind.set(null);
    this.workForm.reset({ type: 'poem', accessModel: 'free', restrictCopying: false });
  }

  private clearPartEditor(): void {
    this.blocks.set([]);
    this.versions.set([]);
    this.draftVersion.set(null);
    this.isDirty.set(false);
    this.lastSavedAt.set(null);
    this.saveError.set('');
    this.localBackup.set(null);
  }

  private tagsFromInput(value: string): string[] {
    return value
      .split(',')
      .map((tag) => tag.trim())
      .filter(Boolean);
  }

  private clearAutosaveTimer(): void {
    if (this.saveTimer) {
      clearTimeout(this.saveTimer);
      this.saveTimer = null;
    }
  }

  private backupKey(partId = this.selectedPartId()): string | null {
    return partId ? `memorial-draft-${partId}` : null;
  }

  private writeLocalBackup(): void {
    const key = this.backupKey();
    if (!key) {
      return;
    }
    try {
      this.document.defaultView?.localStorage.setItem(
        key,
        JSON.stringify({
          savedAt: new Date().toISOString(),
          blocks: this.blocks(),
        } satisfies LocalDraftBackup),
      );
    } catch {
      return;
    }
  }

  private readLocalBackup(partId: string, serverCreatedAt: string | null): void {
    try {
      const raw = this.document.defaultView?.localStorage.getItem(`memorial-draft-${partId}`);
      if (!raw) {
        return;
      }
      const backup = JSON.parse(raw) as LocalDraftBackup;
      if (!Array.isArray(backup.blocks) || !backup.savedAt) {
        return;
      }
      if (!serverCreatedAt || Date.parse(backup.savedAt) > Date.parse(serverCreatedAt)) {
        this.localBackup.set(backup);
      }
    } catch {
      this.localBackup.set(null);
    }
  }

  private removeLocalBackup(): void {
    const key = this.backupKey();
    if (!key) {
      return;
    }
    try {
      this.document.defaultView?.localStorage.removeItem(key);
    } catch {
      return;
    }
    this.localBackup.set(null);
  }

  private errorMessage(error: HttpErrorResponse, fallback: string): string {
    return typeof error.error?.detail === 'string' ? error.error.detail : fallback;
  }
}
