import { TestBed } from '@angular/core/testing';
import { Title } from '@angular/platform-browser';
import { PRIMARY_OUTLET, RouterStateSnapshot } from '@angular/router';
import { AppTitleStrategy, DEFAULT_PAGE_TITLE } from './app-title.strategy';

function snapshotWithData(data: Record<string, unknown>): RouterStateSnapshot {
  return {
    root: {
      data,
      children: [{ data, outlet: PRIMARY_OUTLET, children: [] }],
    },
  } as unknown as RouterStateSnapshot;
}

describe('AppTitleStrategy', () => {
  it('sets "{title} — Memorial" from data.title and falls back to the default title', () => {
    TestBed.configureTestingModule({ providers: [AppTitleStrategy] });
    const strategy = TestBed.inject(AppTitleStrategy);
    const title = TestBed.inject(Title);

    strategy.updateTitle(snapshotWithData({ title: 'Каталог произведений' }));
    expect(title.getTitle()).toBe('Каталог произведений — Memorial');

    strategy.updateTitle(snapshotWithData({}));
    expect(title.getTitle()).toBe(DEFAULT_PAGE_TITLE);
  });
});
