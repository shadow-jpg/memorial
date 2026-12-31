import { PublicBlockDto } from '../public-api/public-api.models';
import {
  DEFAULT_READER_SETTINGS,
  findAnchorBlockIndex,
  findContextOffset,
  hashReaderSettings,
  pickFirstVisibleBlock,
  shouldAcceptServerPosition,
} from './reading-locator';

function block(blockId: string, text: string): PublicBlockDto {
  return {
    blockId,
    type: 'text',
    text,
    level: null,
    mediaAssetId: null,
    imageUrl: null,
    alt: null,
    caption: null,
    source: null,
    rights: null,
    width: null,
    height: null,
  };
}

const saved = {
  blockId: 'b2',
  characterOffset: 12,
  textPrefix: 'средняя ',
  textSuffix: 'строка',
};

describe('reading locator', () => {
  it('hashes settings deterministically and changes the hash with display settings', () => {
    expect(hashReaderSettings(DEFAULT_READER_SETTINGS)).toMatch(/^[0-9a-f]{8}$/);
    expect(hashReaderSettings(DEFAULT_READER_SETTINGS)).toBe(
      hashReaderSettings({ ...DEFAULT_READER_SETTINGS }),
    );
    expect(hashReaderSettings({ ...DEFAULT_READER_SETTINGS, fontSize: 4 })).not.toBe(
      hashReaderSettings(DEFAULT_READER_SETTINGS),
    );
  });

  it('finds an exact context between repeated paragraphs', () => {
    const repeated = 'Тихий свет над рекой.';
    const text = `${repeated} Уникальный левый контекст средняя строка правый край. ${repeated} средняя строка другой край.`;
    expect(findContextOffset(text, 'контекст средняя ', 'строка правый')).toBe(
      text.indexOf('строка правый'),
    );
  });

  it('returns null instead of guessing when context is absent or ambiguous', () => {
    expect(findContextOffset('один и один', 'отсутствует', 'строка')).toBeNull();
    expect(findContextOffset('один и один', 'один', 'другой')).toBeNull();
  });

  it('uses the unique prefix when the suffix was edited', () => {
    const text = 'начало уникальный контекст изменённый конец';
    expect(findContextOffset(text, 'уникальный контекст ', 'старый конец')).toBe(
      text.indexOf('изменённый'),
    );
  });

  it('restores the same block exactly and clamps an excessive offset', () => {
    const result = findAnchorBlockIndex(
      [block('b1', 'первый'), block('b2', 'короткий')],
      { ...saved, characterOffset: 500 },
      'v1',
      'v1',
    );
    expect(result).toEqual({ blockId: 'b2', characterOffset: 8, exact: true, reason: 'exact' });
  });

  it('adjusts an offset in the same block after text was inserted before it', () => {
    const text = 'Новый вставленный абзац. Начало средняя строка продолжается.';
    const result = findAnchorBlockIndex(
      [block('b1', 'первый'), block('b2', text)],
      saved,
      'v2',
      'v1',
    );
    expect(result).toEqual({
      blockId: 'b2',
      characterOffset: text.indexOf('строка'),
      exact: false,
      reason: 'adjusted-offset',
    });
  });

  it('falls back to another block by context after the old block was removed', () => {
    const text = 'Совершенно новый текст. средняя строка остаётся узнаваемой.';
    const result = findAnchorBlockIndex(
      [block('new-1', 'другое'), block('new-2', text)],
      { ...saved, blockId: 'removed' },
      'v2',
      'v1',
    );
    expect(result).toEqual({
      blockId: 'new-2',
      characterOffset: text.indexOf('строка'),
      exact: false,
      reason: 'context-fallback',
    });
  });

  it('falls back to the first text block when neither id nor context survives', () => {
    const result = findAnchorBlockIndex(
      [block('b1', 'новый первый'), block('b2', 'новый второй')],
      { ...saved, blockId: 'removed', textPrefix: 'исчез', textSuffix: 'исчез' },
      'v2',
      'v1',
    );
    expect(result).toEqual({ blockId: 'b1', characterOffset: 0, exact: false, reason: 'fallback-start' });
  });

  it('returns null when the new version contains no text anchors', () => {
    const image = { ...block('image', null as unknown as string), type: 'image' as const, text: null };
    expect(findAnchorBlockIndex([image], saved, 'v2', 'v1')).toBeNull();
  });

  it('keeps the semantic desktop anchor on a mobile layout with different block heights', () => {
    const desktop = { blockId: 'b2', characterOffset: 55, textPrefix: '', textSuffix: '' };
    const mobileBlocks = [block('b1', 'А'.repeat(200)), block('b2', 'Б'.repeat(300))];
    const result = findAnchorBlockIndex(mobileBlocks, desktop, 'same-version', 'same-version');
    expect(result).toMatchObject({ blockId: 'b2', characterOffset: 55, reason: 'exact' });
  });

  it('picks the first block crossing the reading line on desktop and mobile geometry', () => {
    const desktop = [
      { blockId: 'b1', top: -100, bottom: 80, textLength: 100 },
      { blockId: 'b2', top: 90, bottom: 300, textLength: 100 },
    ];
    const mobile = [
      { blockId: 'b1', top: -300, bottom: 70, textLength: 100 },
      { blockId: 'b2', top: 80, bottom: 600, textLength: 100 },
    ];
    expect(pickFirstVisibleBlock(desktop, 96)?.blockId).toBe('b2');
    expect(pickFirstVisibleBlock(mobile, 96)?.blockId).toBe('b2');
  });

  it('does not accept an older server position over a fresh local scroll', () => {
    const local = { updatedAt: '2026-12-31T12:00:00.000Z', clientRevision: 10 };
    expect(
      shouldAcceptServerPosition(local, {
        updatedAt: '2026-12-31T11:59:59.000Z',
        clientRevision: 99,
      }),
    ).toBe(false);
    expect(
      shouldAcceptServerPosition(local, {
        updatedAt: '2026-12-31T12:00:01.000Z',
        clientRevision: 1,
      }),
    ).toBe(true);
  });

  it('uses client revision only as a tie breaker for equal timestamps', () => {
    const timestamp = '2026-12-31T12:00:00.000Z';
    expect(
      shouldAcceptServerPosition(
        { updatedAt: timestamp, clientRevision: 4 },
        { updatedAt: timestamp, clientRevision: 5 },
      ),
    ).toBe(true);
    expect(
      shouldAcceptServerPosition(
        { updatedAt: timestamp, clientRevision: 5 },
        { updatedAt: timestamp, clientRevision: 4 },
      ),
    ).toBe(false);
  });
});
