import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { Subject, of, throwError } from 'rxjs';
import { AuthService } from '../../core/auth/auth.service';
import {
  StudioBlockDto,
  StudioPartDetailResponse,
  StudioPartDto,
  StudioVersionDto,
  StudioWorkDto,
} from '../../core/studio/studio.models';
import { StudioApiService } from '../../core/studio/studio-api.service';
import { createEmptyBlock } from '../../core/studio/studio.utils';
import { StudioEditorPageComponent } from './studio-editor.page';

const work: StudioWorkDto = {
  id: 'work-1',
  authorId: 'author-1',
  ownerUserId: 'user-1',
  title: 'Черновик',
  slug: 'draft',
  type: 'book',
  annotation: '',
  isbn: null,
  publicationYear: null,
  isCompleted: false,
  accessModel: 'free',
  restrictCopying: false,
  isMemorial: false,
  status: 'draft',
  moderationStatus: 'pending',
  submissionStatus: 'none',
  isSubmittedForReview: false,
  moderationRejectionReason: null,
  deletedAt: null,
  hasPublicText: false,
  rightsStatus: 'pending',
  publishedAt: null,
  updatedAt: '2026-12-31T10:00:00Z',
  createdAt: '2026-12-31T10:00:00Z',
  tags: [],
  coverUrl: null,
  coverAlt: null,
  sourceUrl: null,
  partCount: 1,
};
const part: StudioPartDto = {
  id: 'part-1',
  workId: 'work-1',
  title: 'Глава 1',
  slug: 'chapter-1',
  order: 1,
  isPreview: false,
  currentPublishedVersionId: null,
  versionCount: 1,
  deletedAt: null,
};

function textBlock(id: string, text: string): StudioBlockDto {
  return { ...createEmptyBlock('text'), blockId: id, text };
}

function version(blocks: StudioBlockDto[]): StudioVersionDto {
  return {
    id: 'version-1',
    versionNumber: 1,
    createdAt: '2026-12-31T10:00:00Z',
    changeSummary: '',
    isCurrentPublished: false,
    isDraft: true,
    workPartId: 'part-1',
    workId: 'work-1',
    blocks,
  };
}

describe('StudioEditorPageComponent', () => {
  let saveDraft: ReturnType<typeof vi.fn>;
  let getPart: ReturnType<typeof vi.fn>;

  async function setup(
    options: { newWork?: boolean; blocks?: StudioBlockDto[]; partError?: number } = {},
  ) {
    const initialBlocks = options.blocks ?? [textBlock('block-1', 'Начальный текст')];
    const detail: StudioPartDetailResponse = {
      part,
      draft: version(initialBlocks),
      published: null,
      versions: [
        {
          id: 'version-1',
          versionNumber: 1,
          createdAt: '2026-12-31T10:00:00Z',
          changeSummary: '',
          isCurrentPublished: false,
          isDraft: true,
        },
      ],
    };
    saveDraft = vi.fn((partId: string, blocks: StudioBlockDto[]) => of(version(blocks)));
    getPart = vi.fn(() =>
      options.partError
        ? throwError(() => new HttpErrorResponse({ status: options.partError }))
        : of(detail),
    );
    const account = signal({
      userId: 'user-1',
      email: 'a@example.com',
      displayName: 'Автор',
      roles: ['User'],
      emailConfirmed: true,
      twoFactorEnabled: false,
    });
    await TestBed.configureTestingModule({
      imports: [StudioEditorPageComponent],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: {
            paramMap: of(convertToParamMap(options.newWork ? {} : { workId: 'work-1' })),
          },
        },
        { provide: AuthService, useValue: { account } },
        {
          provide: StudioApiService,
          useValue: {
            getWork: vi.fn(() => of({ work, parts: [part] })),
            getPart,
            saveDraft,
            createWork: vi.fn(),
            updateWork: vi.fn(),
            createPart: vi.fn(),
            updatePart: vi.fn(),
            movePart: vi.fn(),
            restoreVersion: vi.fn(),
            submitReview: vi.fn(),
            restoreWork: vi.fn(),
            restorePart: vi.fn(),
            requestUploadTicket: vi.fn(),
            uploadImageToStorage: vi.fn(),
            completeMedia: vi.fn(),
            createExternalMedia: vi.fn(),
          },
        },
      ],
    }).compileComponents();
    const fixture = TestBed.createComponent(StudioEditorPageComponent);
    fixture.detectChanges();
    return fixture;
  }

  it('disables copying restriction outside paid access and resets it on access change', async () => {
    const fixture = await setup({ newWork: true });
    const component = fixture.componentInstance;
    const root = fixture.nativeElement as HTMLElement;
    const checkbox = () => root.querySelector<HTMLInputElement>('#new-restrict-copy')!;
    expect(checkbox().disabled).toBe(true);
    component.workForm.controls.accessModel.setValue('paid');
    fixture.detectChanges();
    expect(checkbox().disabled).toBe(false);
    component.workForm.controls.restrictCopying.setValue(true);
    component.workForm.controls.accessModel.setValue('free');
    fixture.detectChanges();
    expect(component.workForm.controls.restrictCopying.value).toBe(false);
    expect(checkbox().disabled).toBe(true);
  });

  it('moves blocks without changing their stable ids or textarea data', async () => {
    vi.useFakeTimers();
    const fixture = await setup({
      blocks: [textBlock('first', 'Первый'), textBlock('second', 'Второй')],
    });
    const component = fixture.componentInstance;
    component.moveBlock(0, 'down');
    fixture.detectChanges();
    expect(component.blocks().map((block) => block.blockId)).toEqual(['second', 'first']);
    expect(component.blocks().map((block) => block.text)).toEqual(['Второй', 'Первый']);
    const values = Array.from(
      (fixture.nativeElement as HTMLElement).querySelectorAll<HTMLTextAreaElement>(
        '.block-editor textarea',
      ),
    ).map((field) => field.value);
    expect(values).toEqual(['Второй', 'Первый']);
    vi.useRealTimers();
  });

  it('defaults media picker to managed upload, excludes SVG and explains external risks', async () => {
    const fixture = await setup();
    const component = fixture.componentInstance;
    component.imagePickerOpen.set(true);
    fixture.detectChanges();
    const root = fixture.nativeElement as HTMLElement;
    expect(component.imageMode()).toBe('upload');
    expect(root.querySelector<HTMLInputElement>('#image-mode-upload')!.checked).toBe(true);
    const file = root.querySelector<HTMLInputElement>('#image-file-input')!;
    expect(file.getAttribute('accept')).toBe('image/jpeg,image/png,image/webp');
    expect(file.getAttribute('accept')).not.toContain('svg');
    expect(file.getAttribute('accept')).not.toContain('image/*');
    component.imageMode.set('external');
    fixture.detectChanges();
    expect(root.querySelector('.external-media-warning')?.textContent).toContain('приватность');
    expect(root.querySelector('.external-media-warning')?.textContent).toContain('IP');
  });

  it('renders local preview changes as text without creating script elements', async () => {
    vi.useFakeTimers();
    const fixture = await setup();
    const component = fixture.componentInstance;
    component.onBlockTextChange('block-1', 'Изменено <script>alert(1)</script>');
    component.editorMode.set('preview');
    fixture.detectChanges();
    const preview = (fixture.nativeElement as HTMLElement).querySelector('.draft-preview')!;
    expect(preview.textContent).toContain('Изменено <script>alert(1)</script>');
    expect(preview.querySelector('script')).toBeNull();
    expect(preview.textContent).toContain('не опубликована');
    vi.useRealTimers();
  });

  it('shows no access and hides block editors when part loading returns 403', async () => {
    const fixture = await setup({ partError: 403 });
    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelector('h1')?.textContent).toContain('Нет доступа');
    expect(root.querySelector('.block-editor')).toBeNull();
    expect(root.querySelector('.metadata-form')).toBeNull();
  });

  it('debounces autosave and sends the complete block DTOs', async () => {
    vi.useFakeTimers();
    const fixture = await setup();
    const component = fixture.componentInstance;
    component.onBlockTextChange('block-1', 'Новый текст');
    expect(component.isDirty()).toBe(true);
    expect(saveDraft).not.toHaveBeenCalled();
    vi.advanceTimersByTime(2500);
    await Promise.resolve();
    expect(saveDraft).toHaveBeenCalledTimes(1);
    const savedBlocks = saveDraft.mock.calls[0][1] as StudioBlockDto[];
    expect(savedBlocks[0]).toEqual(
      expect.objectContaining({
        blockId: 'block-1',
        text: 'Новый текст',
        level: null,
        mediaAssetId: null,
        imageUrl: null,
        alt: null,
        caption: null,
        source: null,
        rights: null,
        width: null,
        height: null,
        isExternal: false,
      }),
    );
    vi.useRealTimers();
  });

  it('keeps newer typing when an older autosave response arrives and queues the latest snapshot', async () => {
    const firstResponse = new Subject<StudioVersionDto>();
    const secondResponse = new Subject<StudioVersionDto>();
    const fixture = await setup();
    saveDraft
      .mockImplementationOnce(() => firstResponse.asObservable())
      .mockImplementationOnce(() => secondResponse.asObservable());
    const component = fixture.componentInstance;

    component.onBlockTextChange('block-1', 'Первый снимок');
    const firstSave = component.saveDraftNow();
    expect(saveDraft).toHaveBeenCalledTimes(1);
    component.onBlockTextChange('block-1', 'Более свежий текст');
    const queuedSave = component.saveDraftNow();

    firstResponse.next(version([textBlock('block-1', 'Первый снимок')]));
    firstResponse.complete();
    await vi.waitFor(() => expect(saveDraft).toHaveBeenCalledTimes(2));
    expect(component.blocks()[0].text).toBe('Более свежий текст');
    expect(component.isDirty()).toBe(true);
    expect(saveDraft.mock.calls[1][1][0].text).toBe('Более свежий текст');

    secondResponse.next(version([textBlock('block-1', 'Более свежий текст')]));
    secondResponse.complete();
    await Promise.all([firstSave, queuedSave]);
    expect(component.blocks()[0].text).toBe('Более свежий текст');
    expect(component.isDirty()).toBe(false);
    fixture.destroy();
  });

  it('does not send an image with empty alt and keeps an accessible save error', async () => {
    vi.useFakeTimers();
    const image = { ...createEmptyBlock('image'), mediaAssetId: 'media-1', rights: 'Моё фото' };
    const fixture = await setup({ blocks: [image] });
    const component = fixture.componentInstance;
    component.markDirty();
    const saved = await component.saveDraftNow();
    fixture.detectChanges();
    expect(saved).toBe(false);
    expect(saveDraft).not.toHaveBeenCalled();
    expect(component.saveError()).toContain('alt-текст');
    expect(
      (fixture.nativeElement as HTMLElement).querySelector('.save-error')?.textContent,
    ).toContain('alt-текст');
    vi.useRealTimers();
  });
});
