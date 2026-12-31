import { PublicBlockDto } from '../public-api/public-api.models';

export type ReaderFont = 'serif' | 'sans';
export type ReaderMargin = 'narrow' | 'medium' | 'wide';
export type ReaderColumn = 'narrow' | 'medium' | 'wide';
export type ReaderTheme = 'app' | 'paper' | 'dark';

export interface ReaderDisplaySettings {
  font: ReaderFont;
  fontSize: number;
  lineHeight: 1.5 | 1.7 | 2;
  margins: ReaderMargin;
  column: ReaderColumn;
  theme: ReaderTheme;
}

export const DEFAULT_READER_SETTINGS: ReaderDisplaySettings = {
  font: 'serif',
  fontSize: 2,
  lineHeight: 1.7,
  margins: 'medium',
  column: 'medium',
  theme: 'app',
};

export interface AnchorSearchInput {
  blockId: string;
  characterOffset: number;
  textPrefix: string;
  textSuffix: string;
}

export interface AnchorMatch {
  blockId: string;
  characterOffset: number;
  exact: boolean;
  reason: 'exact' | 'adjusted-offset' | 'context-fallback' | 'fallback-start';
}

export interface VisibleBlockRect {
  blockId: string;
  top: number;
  bottom: number;
  textLength: number;
}

export function hashReaderSettings(settings: ReaderDisplaySettings): string {
  const value = JSON.stringify([
    settings.font,
    settings.fontSize,
    settings.lineHeight,
    settings.margins,
    settings.column,
    settings.theme,
  ]);
  let hash = 0x811c9dc5;
  for (let index = 0; index < value.length; index += 1) {
    hash ^= value.charCodeAt(index);
    hash = Math.imul(hash, 0x01000193);
  }
  return (hash >>> 0).toString(16).padStart(8, '0');
}

export function findContextOffset(text: string, prefix: string, suffix: string): number | null {
  if (!prefix) {
    if (!suffix) {
      return null;
    }
    const suffixIndex = text.indexOf(suffix);
    return suffixIndex >= 0 && text.indexOf(suffix, suffixIndex + 1) < 0 ? suffixIndex : null;
  }

  let searchFrom = 0;
  let singlePrefixOffset: number | null = null;
  let prefixCount = 0;
  while (searchFrom <= text.length - prefix.length) {
    const index = text.indexOf(prefix, searchFrom);
    if (index < 0) {
      break;
    }
    const offset = index + prefix.length;
    prefixCount += 1;
    singlePrefixOffset = offset;
    if (text.slice(offset, offset + suffix.length) === suffix) {
      return offset;
    }
    searchFrom = index + 1;
  }
  return prefixCount === 1 ? singlePrefixOffset : null;
}

function blockText(block: PublicBlockDto): string {
  return block.text ?? '';
}

function isTextAnchorBlock(block: PublicBlockDto): boolean {
  return ['text', 'heading', 'quote', 'footnote'].includes(block.type) && blockText(block).length > 0;
}

export function findAnchorBlockIndex(
  blocks: PublicBlockDto[],
  saved: AnchorSearchInput,
  currentVersionId: string,
  savedVersionId: string,
): AnchorMatch | null {
  const textBlocks = blocks.filter(isTextAnchorBlock);
  if (textBlocks.length === 0) {
    return null;
  }
  const sameBlock = textBlocks.find((block) => block.blockId === saved.blockId);
  const clamp = (offset: number, text: string) => Math.max(0, Math.min(offset, text.length));

  if (sameBlock && savedVersionId === currentVersionId) {
    return {
      blockId: sameBlock.blockId,
      characterOffset: clamp(saved.characterOffset, blockText(sameBlock)),
      exact: true,
      reason: 'exact',
    };
  }

  if (sameBlock) {
    const text = blockText(sameBlock);
    const contextOffset = findContextOffset(text, saved.textPrefix, saved.textSuffix);
    if (contextOffset !== null) {
      const sameOffset = contextOffset === clamp(saved.characterOffset, text);
      return {
        blockId: sameBlock.blockId,
        characterOffset: contextOffset,
        exact: sameOffset,
        reason: sameOffset ? 'exact' : 'adjusted-offset',
      };
    }
    if (!saved.textPrefix && saved.characterOffset <= text.length) {
      return {
        blockId: sameBlock.blockId,
        characterOffset: clamp(saved.characterOffset, text),
        exact: false,
        reason: 'adjusted-offset',
      };
    }
  }

  for (const block of textBlocks) {
    const offset = findContextOffset(blockText(block), saved.textPrefix, saved.textSuffix);
    if (offset !== null) {
      return {
        blockId: block.blockId,
        characterOffset: offset,
        exact: false,
        reason: 'context-fallback',
      };
    }
  }

  return {
    blockId: textBlocks[0].blockId,
    characterOffset: 0,
    exact: false,
    reason: 'fallback-start',
  };
}

export function pickFirstVisibleBlock(
  blocks: VisibleBlockRect[],
  anchorTop: number,
): VisibleBlockRect | null {
  return blocks.find((block) => block.textLength > 0 && block.bottom > anchorTop) ?? null;
}

export function shouldAcceptServerPosition(
  local: Pick<PositionTimestamp, 'updatedAt' | 'clientRevision'> | null,
  server: Pick<PositionTimestamp, 'updatedAt' | 'clientRevision'>,
): boolean {
  if (!local) {
    return true;
  }
  const localTime = Date.parse(local.updatedAt);
  const serverTime = Date.parse(server.updatedAt);
  if (serverTime !== localTime) {
    return serverTime > localTime;
  }
  return server.clientRevision > local.clientRevision;
}

interface PositionTimestamp {
  updatedAt: string;
  clientRevision: number;
}

export function computeCharacterOffsetInElement(element: HTMLElement, anchorTop: number): number {
  const document = element.ownerDocument;
  const walker = document.createTreeWalker(element, NodeFilter.SHOW_TEXT);
  let globalOffset = 0;
  let node = walker.nextNode();
  let sawLayout = false;
  while (node) {
    const length = node.textContent?.length ?? 0;
    if (length > 0) {
      const wholeRange = document.createRange();
      wholeRange.selectNodeContents(node);
      if (typeof wholeRange.getBoundingClientRect !== 'function') {
        return 0;
      }
      const nodeRect = wholeRange.getBoundingClientRect();
      if (nodeRect.width !== 0 || nodeRect.height !== 0) {
        sawLayout = true;
      }
      if (nodeRect.bottom > anchorTop) {
        let low = 0;
        let high = length;
        while (low < high) {
          const middle = Math.floor((low + high) / 2);
          const range = document.createRange();
          range.setStart(node, middle);
          range.setEnd(node, Math.min(length, middle + 1));
          const rect = range.getBoundingClientRect();
          if (rect.top >= anchorTop) {
            high = middle;
          } else {
            low = middle + 1;
          }
        }
        return globalOffset + Math.min(low, length);
      }
    }
    globalOffset += length;
    node = walker.nextNode();
  }
  return sawLayout ? globalOffset : 0;
}

export function createRangeAtCharacterOffset(
  element: HTMLElement,
  requestedOffset: number,
): Range | null {
  const document = element.ownerDocument;
  const walker = document.createTreeWalker(element, NodeFilter.SHOW_TEXT);
  let remaining = Math.max(0, requestedOffset);
  let node = walker.nextNode();
  let lastNode: Node | null = null;
  while (node) {
    const length = node.textContent?.length ?? 0;
    lastNode = node;
    if (remaining <= length) {
      const range = document.createRange();
      range.setStart(node, remaining);
      range.setEnd(node, Math.min(length, remaining + 1));
      return range;
    }
    remaining -= length;
    node = walker.nextNode();
  }
  if (!lastNode) {
    return null;
  }
  const range = document.createRange();
  range.selectNodeContents(lastNode);
  range.collapse(false);
  return range;
}
