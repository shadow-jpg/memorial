import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { ModerationApiService } from '../../core/moderation/moderation-api.service';
import { StaffMemoryBookEntryDto } from '../../core/moderation/moderation.models';
import { MemoryBookModerationPanelComponent } from './memory-book-moderation-panel.component';

function entry(status: StaffMemoryBookEntryDto['status']): StaffMemoryBookEntryDto {
  return {
    id: 'entry-1', authorUserId: 'user-1', authorDisplayName: 'Читатель',
    text: 'Личное воспоминание о поэте', status, createdAt: '2026-12-30T10:00:00Z',
    moderatedAt: null, moderationReason: null, spamSuspected: true,
  };
}

describe('MemoryBookModerationPanelComponent', () => {
  let rejectMemoryBookEntry: ReturnType<typeof vi.fn>;
  let returnMemoryBookEntryToPending: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    Object.defineProperty(HTMLDialogElement.prototype, 'showModal', {
      configurable: true, value() { this.open = true; },
    });
    Object.defineProperty(HTMLDialogElement.prototype, 'close', {
      configurable: true, value() { this.open = false; },
    });
    rejectMemoryBookEntry = vi.fn(() => of(entry('rejected')));
    returnMemoryBookEntryToPending = vi.fn(() => of(entry('pending')));
  });

  async function setup(status: StaffMemoryBookEntryDto['status'] = 'pending') {
    await TestBed.configureTestingModule({
      imports: [MemoryBookModerationPanelComponent],
      providers: [{
        provide: ModerationApiService,
        useValue: {
          listMemoryBookForStaff: vi.fn(() => of({ items: [entry(status)] })),
          approveMemoryBookEntry: vi.fn(() => of(entry('approved'))),
          rejectMemoryBookEntry,
          returnMemoryBookEntryToPending,
        },
      }],
    }).compileComponents();
    const fixture = TestBed.createComponent(MemoryBookModerationPanelComponent);
    fixture.detectChanges();
    return fixture;
  }

  it('shows spam signal and has no deletion buttons', async () => {
    const fixture = await setup();
    const root = fixture.nativeElement as HTMLElement;
    expect(root.textContent).toContain('Возможный спам');
    const buttons = Array.from(root.querySelectorAll('button')).map((item) => item.textContent ?? '');
    expect(buttons.some((text) => text.includes('Удал'))).toBe(false);
  });

  it('requires reject reason and calls reject with it', async () => {
    const fixture = await setup();
    const root = fixture.nativeElement as HTMLElement;
    const reject = Array.from(root.querySelectorAll<HTMLButtonElement>('button')).find((item) => item.textContent === 'Отклонить с причиной')!;
    reject.click();
    fixture.detectChanges();
    const confirm = root.querySelector<HTMLButtonElement>('.memory-reject-confirm')!;
    expect(confirm.disabled).toBe(true);
    expect(rejectMemoryBookEntry).not.toHaveBeenCalled();
    const reason = root.querySelector<HTMLTextAreaElement>('#memory-reject-reason')!;
    reason.value = 'Не относится к воспоминаниям';
    reason.dispatchEvent(new Event('input', { bubbles: true }));
    fixture.detectChanges();
    expect(confirm.disabled).toBe(false);
    root.querySelector<HTMLFormElement>('.dialog-form')!.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
    expect(rejectMemoryBookEntry).toHaveBeenCalledWith('entry-1', 'Не относится к воспоминаниям');
  });

  it('returns an approved entry to pending without deleting it', async () => {
    const fixture = await setup('approved');
    const root = fixture.nativeElement as HTMLElement;
    const button = Array.from(root.querySelectorAll<HTMLButtonElement>('button')).find((item) => item.textContent === 'Вернуть на премодерацию')!;
    button.click();
    expect(returnMemoryBookEntryToPending).toHaveBeenCalledWith('entry-1');
  });
});
