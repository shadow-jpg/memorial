import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { ModerationApiService } from '../../core/moderation/moderation-api.service';
import { ModerationAppealDto } from '../../core/moderation/moderation.models';
import { MoratoriumAppealsPanelComponent } from './moratorium-appeals-panel.component';

const appeal: ModerationAppealDto = {
  id: 'appeal-1', moratoriumId: 'mor-1', appellantUserId: 'author-1',
  text: 'Прошу пересмотреть ограничение', status: 'pending', createdAt: '2026-12-31T10:00:00Z',
  reviewedByUserId: null, reviewedAt: null, reviewerNote: null,
};

describe('MoratoriumAppealsPanelComponent', () => {
  let resolveMoratoriumAppeal: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    resolveMoratoriumAppeal = vi.fn(() => of({ ...appeal, status: 'accepted' as const }));
  });

  async function setup() {
    await TestBed.configureTestingModule({
      imports: [MoratoriumAppealsPanelComponent],
      providers: [{
        provide: ModerationApiService,
        useValue: {
          listMoratoriumAppeals: vi.fn(() => of([appeal])),
          resolveMoratoriumAppeal,
        },
      }],
    }).compileComponents();
    const fixture = TestBed.createComponent(MoratoriumAppealsPanelComponent);
    fixture.detectChanges();
    return fixture;
  }

  it('requires note and then resolves with accepted decision', async () => {
    const fixture = await setup();
    const root = fixture.nativeElement as HTMLElement;
    const accept = Array.from(root.querySelectorAll<HTMLButtonElement>('button')).find((item) => item.textContent?.includes('Удовлетворить апелляцию'))!;
    accept.click();
    fixture.detectChanges();
    expect(resolveMoratoriumAppeal).not.toHaveBeenCalled();
    expect(root.textContent).toContain('Укажите мотивировку решения');
    const note = root.querySelector<HTMLTextAreaElement>('#appeal-note-appeal-1')!;
    note.value = 'Ограничение признано ошибочным';
    accept.click();
    expect(resolveMoratoriumAppeal).toHaveBeenCalledWith('appeal-1', {
      decision: 'accepted', note: 'Ограничение признано ошибочным',
    });
  });
});
