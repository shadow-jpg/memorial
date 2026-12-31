import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { ModerationApiService } from '../../core/moderation/moderation-api.service';
import { MoratoriumDto } from '../../core/moderation/moderation.models';
import { MoratoriumsPanelComponent } from './moratoriums-panel.component';

const active: MoratoriumDto = {
  id: 'mor-1', targetType: 'work', targetId: 'work-1', workId: 'work-1', workVersionId: null,
  reasonCode: 'rights-claim', reasonText: 'Проверка прав по жалобе', internalNote: null,
  createdBy: 'moderator-1', createdAt: '2026-12-30T10:00:00Z', startsAt: '2026-12-30T10:00:00Z',
  endsAt: null, isIndefinite: true, liftedBy: null, liftedAt: null, liftReason: null,
  status: 'active', history: [],
};

describe('MoratoriumsPanelComponent', () => {
  let createMoratorium: ReturnType<typeof vi.fn>;
  let liftMoratorium: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    Object.defineProperty(HTMLDialogElement.prototype, 'showModal', {
      configurable: true, value() { this.open = true; },
    });
    Object.defineProperty(HTMLDialogElement.prototype, 'close', {
      configurable: true, value() { this.open = false; this.dispatchEvent(new Event('close')); },
    });
    createMoratorium = vi.fn(() => of(active));
    liftMoratorium = vi.fn(() => of({ ...active, status: 'lifted' as const }));
  });

  async function setup() {
    await TestBed.configureTestingModule({
      imports: [MoratoriumsPanelComponent],
      providers: [{
        provide: ModerationApiService,
        useValue: {
          listMoratoriums: vi.fn(() => of([active])),
          createMoratorium,
          liftMoratorium,
          extendMoratorium: vi.fn(() => of(active)),
          updateMoratoriumReason: vi.fn(() => of(active)),
        },
      }],
    }).compileComponents();
    const fixture = TestBed.createComponent(MoratoriumsPanelComponent);
    fixture.detectChanges();
    return fixture;
  }

  function fill(root: HTMLElement, selector: string, value: string): void {
    const field = root.querySelector<HTMLInputElement | HTMLTextAreaElement>(selector)!;
    field.value = value;
    field.dispatchEvent(new Event('input', { bubbles: true }));
  }

  it('defaults to 48 hours, sends part target and switches indefinite to null', async () => {
    const fixture = await setup();
    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelector<HTMLSelectElement>('.moratorium-duration-select')!.value).toBe('48');
    const type = root.querySelector<HTMLSelectElement>('#moratorium-target-type')!;
    type.value = 'part';
    type.dispatchEvent(new Event('change', { bubbles: true }));
    fill(root, '#moratorium-target-id', 'part-guid');
    fill(root, '#moratorium-reason-text', 'Проверка конкретной главы');
    root.querySelector<HTMLFormElement>('.panel-form')!.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
    expect(createMoratorium.mock.calls[0][0]).toMatchObject({
      targetType: 'part', targetId: 'part-guid', durationHours: 48, isIndefinite: false,
    });

    const duration = root.querySelector<HTMLSelectElement>('.moratorium-duration-select')!;
    duration.value = 'indefinite';
    duration.dispatchEvent(new Event('change', { bubbles: true }));
    fill(root, '#moratorium-target-id', 'part-guid-2');
    fill(root, '#moratorium-reason-text', 'До отдельного решения');
    root.querySelector<HTMLFormElement>('.panel-form')!.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
    expect(createMoratorium.mock.calls[1][0]).toMatchObject({ durationHours: null, isIndefinite: true });
    expect(root.textContent).toContain('Пока не сниму — срок окончания не установлен');
  });

  it('does not call create API without meaningful reason', async () => {
    const fixture = await setup();
    const root = fixture.nativeElement as HTMLElement;
    fill(root, '#moratorium-target-id', 'work-guid');
    root.querySelector<HTMLFormElement>('.panel-form')!.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
    fixture.detectChanges();
    expect(createMoratorium).not.toHaveBeenCalled();
    expect(root.textContent).toContain('обоснование не короче 5 символов');
  });

  it('requires lift reason and then calls lift with that reason', async () => {
    const fixture = await setup();
    const root = fixture.nativeElement as HTMLElement;
    const liftButton = Array.from(root.querySelectorAll<HTMLButtonElement>('button')).find((item) => item.textContent === 'Снять мораторий')!;
    liftButton.click();
    fixture.detectChanges();
    const confirm = root.querySelector<HTMLButtonElement>('.moratorium-action-confirm')!;
    expect(confirm.disabled).toBe(true);
    fill(root, '#moratorium-action-reason', 'Ограничение было ошибочным');
    fixture.detectChanges();
    expect(confirm.disabled).toBe(false);
    root.querySelector<HTMLFormElement>('.dialog-form')!.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
    expect(liftMoratorium).toHaveBeenCalledWith('mor-1', 'Ограничение было ошибочным');
    const buttons = Array.from(root.querySelectorAll('button')).map((item) => item.textContent ?? '');
    expect(buttons.some((text) => text.includes('Удалить полностью'))).toBe(false);
  });
});
