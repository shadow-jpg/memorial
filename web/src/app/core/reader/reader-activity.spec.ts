import { ReaderActivityTracker } from './reader-activity';
import { ReaderSyncService } from './reader-sync.service';

describe('ReaderActivityTracker', () => {
  let queueActivity: ReturnType<typeof vi.fn>;
  let tracker: ReaderActivityTracker;

  beforeEach(() => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date('2026-12-31T12:00:00Z'));
    Object.defineProperty(document, 'visibilityState', { value: 'visible', configurable: true });
    queueActivity = vi.fn(() => Promise.resolve());
    tracker = new ReaderActivityTracker(document, { queueActivity } as unknown as ReaderSyncService);
  });

  afterEach(() => {
    tracker.destroy();
    vi.useRealTimers();
  });

  it('queues a real visible interval after interaction', () => {
    tracker.noteInteraction('w1', 'p1');
    vi.advanceTimersByTime(20_000);
    tracker.closeCurrent();
    expect(queueActivity).toHaveBeenCalledOnce();
    expect(queueActivity.mock.calls[0][0]).toMatchObject({
      workId: 'w1', workPartId: 'p1', activeSeconds: 20, wasVisible: true, hadInteraction: true,
    });
  });

  it('discards tiny intervals and does not start in a hidden tab', () => {
    Object.defineProperty(document, 'visibilityState', { value: 'hidden', configurable: true });
    tracker.noteInteraction('w1', 'p1');
    tracker.closeCurrent(Date.now(), true);
    expect(queueActivity).not.toHaveBeenCalled();

    Object.defineProperty(document, 'visibilityState', { value: 'visible', configurable: true });
    tracker.noteInteraction('w1', 'p1');
    vi.advanceTimersByTime(5_000);
    tracker.closeCurrent();
    expect(queueActivity).not.toHaveBeenCalled();
  });

  it('stops accruing time after the idle limit instead of rewarding an overnight tab', () => {
    tracker.noteInteraction('w1', 'p1');
    vi.advanceTimersByTime(91_000);
    const countAfterIdle = queueActivity.mock.calls.length;
    expect(countAfterIdle).toBeLessThanOrEqual(3);
    vi.advanceTimersByTime(8 * 60 * 60 * 1000);
    expect(queueActivity.mock.calls.length).toBe(countAfterIdle);
  });

  it('closes a visible active interval on pagehide', () => {
    tracker.noteInteraction('w1', 'p1');
    vi.advanceTimersByTime(18_000);
    tracker.pagehide();
    expect(queueActivity).toHaveBeenCalledOnce();
    expect(queueActivity.mock.calls[0][0].activeSeconds).toBe(18);
  });
});
