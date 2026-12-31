import { ChangeDetectionStrategy, Component, input, signal } from '@angular/core';
import { StudioBlockDto } from '../../core/studio/studio.models';

@Component({
  selector: 'app-block-view',
  imports: [],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="block-view">
      @for (block of blocks(); track block.blockId) {
        @switch (block.type) {
          @case ('text') {
            <p class="poem-line-block">{{ block.text }}</p>
          }
          @case ('heading') {
            @if (block.level === 3) {
              <h3>{{ block.text }}</h3>
            } @else {
              <h2>{{ block.text }}</h2>
            }
          }
          @case ('quote') {
            <blockquote class="prose-quote">{{ block.text }}</blockquote>
          }
          @case ('image') {
            @if (safeImageUrl(block); as imageUrl) {
              <figure class="text-figure">
                @if (!imageErrors().has(block.blockId)) {
                  <img
                    [src]="imageUrl"
                    [alt]="block.alt || ''"
                    [attr.width]="block.width"
                    [attr.height]="block.height"
                    loading="lazy"
                    (error)="markImageError(block.blockId)"
                  />
                } @else {
                  <p class="alert-error" role="alert">
                    Изображение недоступно. Проверьте внешний или медиаисточник.
                    <a [href]="imageUrl" rel="ugc nofollow noopener">Открыть источник</a>
                  </p>
                }
                @if (block.isExternal) {
                  <p class="external-warning">
                    Внешний источник: доступность изображения и приватность читателей зависят от
                    чужого сервера.
                  </p>
                }
                <figcaption>
                  @if (block.caption) {
                    <span>{{ block.caption }}</span>
                  }
                  @if (block.source) {
                    <span>Источник: {{ block.source }}</span>
                  }
                  @if (block.rights) {
                    <span>Права: {{ block.rights }}</span>
                  }
                </figcaption>
              </figure>
            } @else {
              <p class="alert-error" role="alert">
                У изображения отсутствует безопасный HTTPS- или медиаадрес.
              </p>
            }
          }
          @case ('footnote') {
            <aside class="footnote">{{ block.text }}</aside>
          }
          @case ('pageBreak') {
            <hr class="page-break" aria-label="Разрыв страницы" />
          }
        }
      }
    </div>
  `,
  styles: `
    .block-view {
      font-family: var(--font-serif);
      font-size: var(--reading-size);
      line-height: 1.75;
    }
    .poem-line-block {
      margin-block: 0 1.5em;
      white-space: pre-line;
      overflow-wrap: anywhere;
    }
    .prose-quote {
      margin: 2rem 0;
      padding-inline-start: 1.25rem;
      border-inline-start: 3px solid var(--accent);
      color: var(--muted);
    }
    .text-figure {
      margin: 2rem 0;
    }
    .text-figure img {
      inline-size: auto;
      max-inline-size: 100%;
      block-size: auto;
    }
    .text-figure figcaption {
      display: grid;
      gap: 0.25rem;
      padding-block: 0.75rem;
      color: var(--muted);
      font-family: var(--font-sans);
      font-size: 0.85rem;
    }
    .external-warning {
      padding: 0.65rem;
      background: var(--warning-soft);
      color: var(--text);
      font-family: var(--font-sans);
      font-size: 0.85rem;
    }
    .footnote {
      margin-block: 2rem;
      padding: 1rem;
      border-block-start: 1px solid var(--border);
      color: var(--muted);
      font-size: 0.9em;
    }
    .page-break {
      margin-block: 3rem;
      border: 0;
      border-block-start: 1px solid var(--border);
    }
  `,
})
export class BlockViewComponent {
  readonly blocks = input.required<readonly StudioBlockDto[]>();
  protected readonly imageErrors = signal<ReadonlySet<string>>(new Set());

  protected safeImageUrl(block: StudioBlockDto): string | null {
    const url = block.imageUrl;
    return url && (url.startsWith('https://') || url.startsWith('/')) ? url : null;
  }

  protected markImageError(blockId: string): void {
    this.imageErrors.update((errors) => new Set(errors).add(blockId));
  }
}
