import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { ModerationApiService } from '../../core/moderation/moderation-api.service';
import { ModerationMetricsDto } from '../../core/moderation/moderation.models';
import { ModerationMetricsPanelComponent } from './moderation-metrics-panel.component';

const metrics: ModerationMetricsDto = {
  generatedAt: '2026-12-31T10:00:00Z', queueSize: 3, pendingSubmissionsCount: 1,
  pendingMemoryBookCount: 1, pendingAppealsCount: 1, medianFirstDecisionHours: null,
  p95FirstDecisionHours: null, appealOverturnRate: null, sampleSizeDecisions: 0,
  sampleSizeAppeals: 0, note: 'Доля отменённых апелляций не равна полной частоте ошибок.',
};

describe('ModerationMetricsPanelComponent', () => {
  it('shows insufficient data instead of zero and renders the server note', async () => {
    await TestBed.configureTestingModule({
      imports: [ModerationMetricsPanelComponent],
      providers: [{
        provide: ModerationApiService,
        useValue: {
          getModerationMetrics: () => of(metrics),
          getUserReputation: vi.fn(),
        },
      }],
    }).compileComponents();
    const fixture = TestBed.createComponent(ModerationMetricsPanelComponent);
    fixture.detectChanges();
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text.match(/недостаточно данных/g)).toHaveLength(3);
    expect(text).toContain('Доля отменённых апелляций не равна полной частоте ошибок');
    expect(text).not.toContain('0.0 ч');
  });
});
