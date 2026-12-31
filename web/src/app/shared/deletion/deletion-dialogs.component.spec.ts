import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { Subject, of, throwError } from 'rxjs';
import { DeletionPreviewDto, DeletionResult, StudioPartDto } from '../../core/studio/studio.models';
import { StudioApiService } from '../../core/studio/studio-api.service';
import { DeletionCompletedEvent, DeletionDialogsComponent } from './deletion-dialogs.component';

function makePreview(
  mode: 'soft' | 'hard',
  targetKind: 'work' | 'part' = 'work',
  requiresReauthentication = true,
): DeletionPreviewDto {
  return {
    mode,
    targetKind,
    targetId: targetKind === 'work' ? 'work-1' : 'part-1',
    objectTitle: 'Точное название',
    impact: { chapters: 3, versions: 7, images: 2, comments: 4, libraryEntries: 5 },
    requiresExactTitle: mode === 'hard',
    requiresReauthentication,
    confirmationToken: mode === 'hard' ? 'opaque-token' : null,
    expiresAt: null,
    warnings: ['Общие файлы сохранятся при наличии ссылок.'],
  };
}

describe('DeletionDialogsComponent', () => {
  let deletionPreview: ReturnType<typeof vi.fn>;
  let softDeleteWork: ReturnType<typeof vi.fn>;
  let softDeletePart: ReturnType<typeof vi.fn>;
  let hardDeleteWork: ReturnType<typeof vi.fn>;
  let hardDeletePart: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    Object.defineProperty(HTMLDialogElement.prototype, 'showModal', {
      configurable: true,
      value() {
        this.open = true;
      },
    });
    Object.defineProperty(HTMLDialogElement.prototype, 'close', {
      configurable: true,
      value() {
        this.open = false;
        this.dispatchEvent(new Event('close'));
      },
    });
    deletionPreview = vi.fn((_kind: string, _id: string, mode: 'soft' | 'hard') =>
      of(makePreview(mode)),
    );
    softDeleteWork = vi.fn(() => of({ id: 'work-1' }));
    softDeletePart = vi.fn(() => of({ id: 'part-1' } as StudioPartDto));
    hardDeleteWork = vi.fn(() => of({ deleted: true, alreadyDeleted: false }));
    hardDeletePart = vi.fn(() => of({ deleted: true, alreadyDeleted: false }));
  });

  async function setup() {
    await TestBed.configureTestingModule({
      imports: [DeletionDialogsComponent],
      providers: [
        {
          provide: StudioApiService,
          useValue: {
            deletionPreview,
            softDeleteWork,
            softDeletePart,
            hardDeleteWork,
            hardDeletePart,
          },
        },
      ],
    }).compileComponents();
    const fixture = TestBed.createComponent(DeletionDialogsComponent);
    fixture.detectChanges();
    return fixture;
  }

  it('opens only soft dialog, shows five metrics and never asks exact title', async () => {
    const fixture = await setup();
    const component = fixture.componentInstance;
    const completed = vi.fn<(event: DeletionCompletedEvent) => void>();
    component.completed.subscribe(completed);
    component.open('work', 'work-1', 'soft');
    fixture.detectChanges();
    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelector<HTMLDialogElement>('.soft-dialog')!.open).toBe(true);
    expect(root.querySelector<HTMLDialogElement>('.hard-step1-dialog')!.open).toBe(false);
    expect(root.querySelector('.soft-dialog')?.textContent).toContain('Записи библиотеки');
    expect(root.querySelector('.soft-dialog .impact-list')?.textContent).toContain('7');
    expect(root.querySelector('.soft-dialog .hard-title-input')).toBeNull();
    root.querySelector<HTMLButtonElement>('.soft-confirm-btn')!.click();
    expect(softDeleteWork).toHaveBeenCalledWith('work-1', null);
    expect(completed).toHaveBeenCalledWith(
      expect.objectContaining({ kind: 'soft', targetKind: 'work' }),
    );
  });

  it('keeps hard delete out of step one and enables submit only for exact title and password', async () => {
    const fixture = await setup();
    const component = fixture.componentInstance;
    component.open('work', 'work-1', 'hard');
    fixture.detectChanges();
    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelector('.hard-step1-dialog .hard-confirm-btn')).toBeNull();
    root.querySelector<HTMLButtonElement>('.hard-continue-btn')!.click();
    fixture.detectChanges();
    expect(root.querySelector<HTMLDialogElement>('.hard-step2-dialog')!.open).toBe(true);
    expect(hardDeleteWork).not.toHaveBeenCalled();
    component.exactTitle.set('точное название');
    component.password.set('secret');
    fixture.detectChanges();
    expect(root.querySelector<HTMLButtonElement>('.hard-confirm-btn')!.disabled).toBe(true);
    component.exactTitle.set('Точное название');
    fixture.detectChanges();
    expect(root.querySelector<HTMLButtonElement>('.hard-confirm-btn')!.disabled).toBe(false);
  });

  it('prevents double submit and clears password and token after success', async () => {
    const pending = new Subject<DeletionResult>();
    hardDeleteWork.mockReturnValue(pending.asObservable());
    const fixture = await setup();
    const component = fixture.componentInstance;
    component.open('work', 'work-1', 'hard');
    component.continueHard();
    component.exactTitle.set('Точное название');
    component.password.set('secret');
    component.submitHard();
    component.submitHard();
    expect(hardDeleteWork).toHaveBeenCalledTimes(1);
    pending.next({ deleted: true, alreadyDeleted: false });
    pending.complete();
    fixture.detectChanges();
    expect(component.password()).toBe('');
    expect(component.preview()).toBeNull();
    expect(
      (fixture.nativeElement as HTMLElement).querySelector<HTMLDialogElement>('.hard-step2-dialog')!
        .open,
    ).toBe(false);
  });

  it('keeps step two open on 403, clears password and announces the error', async () => {
    hardDeleteWork.mockReturnValue(
      throwError(
        () => new HttpErrorResponse({ status: 403, error: { code: 'reauthentication_required' } }),
      ),
    );
    const fixture = await setup();
    const component = fixture.componentInstance;
    component.open('work', 'work-1', 'hard');
    component.continueHard();
    component.exactTitle.set('Точное название');
    component.password.set('wrong');
    component.submitHard();
    fixture.detectChanges();
    const root = fixture.nativeElement as HTMLElement;
    expect(component.password()).toBe('');
    expect(root.querySelector<HTMLDialogElement>('.hard-step2-dialog')!.open).toBe(true);
    expect(root.querySelector('.hard-step2-dialog [role="alert"]')?.textContent).toContain(
      'Неверный пароль',
    );
  });

  it('uses part endpoints rather than work endpoints', async () => {
    deletionPreview.mockImplementation(() => of(makePreview('hard', 'part', false)));
    const fixture = await setup();
    const component = fixture.componentInstance;
    component.open('part', 'part-1', 'hard');
    component.continueHard();
    component.exactTitle.set('Точное название');
    component.submitHard();
    expect(deletionPreview).toHaveBeenCalledWith('part', 'part-1', 'hard');
    expect(hardDeletePart).toHaveBeenCalledWith(
      'part-1',
      expect.objectContaining({ exactTitle: 'Точное название' }),
    );
    expect(hardDeleteWork).not.toHaveBeenCalled();
  });
});
