import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ArchiveMediaItemDto, MemorialResponse } from '../../core/public-api/public-api.models';
import { PublicApiService } from '../../core/public-api/public-api.service';
import { SeoService } from '../../core/seo/seo.service';
import { MemoryBookComponent } from '../../features/memorial/memory-book.component';

@Component({
  selector: 'app-memorial-page',
  imports: [RouterLink, MemoryBookComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './memorial.page.html',
  styleUrl: './memorial.page.css',
})
export class MemorialPageComponent {
  private readonly api = inject(PublicApiService);
  private readonly seo = inject(SeoService);
  protected readonly data = signal<MemorialResponse | null>(null);
  protected readonly loading = signal(true);
  protected readonly failed = signal(false);

  constructor() {
    const destroyRef = inject(DestroyRef);
    destroyRef.onDestroy(() => this.seo.clearJsonLd());
    this.seo.setMeta({
      title: 'Валерий Егорович Свистунов — мемориальный архив',
      description: 'Биография, хронология, библиография и проверенные материалы мемориального архива Валерия Егоровича Свистунова.',
      canonicalUrl: this.seo.absoluteUrl('/memorial'),
      robots: 'index, follow',
      jsonLd: {
        '@context': 'https://schema.org',
        '@type': 'Person',
        name: 'Валерий Егорович Свистунов',
        birthDate: '1947-01-17',
      },
    });
    this.api
      .getMemorial()
      .pipe(takeUntilDestroyed())
      .subscribe({
        next: (data) => {
          this.data.set(data);
          this.loading.set(false);
          this.seo.setMeta({
            title: `${data.poetName} — мемориальный архив`,
            description: `Биография, хронология и библиография: ${data.birthPlace}, дата рождения ${this.formatBirthDate(data.bornOn)}.`,
            canonicalUrl: this.seo.absoluteUrl('/memorial'),
            robots: 'index, follow',
            jsonLd: {
              '@context': 'https://schema.org',
              '@type': 'Person',
              name: data.poetName,
              birthDate: data.bornOn,
              birthPlace: data.birthPlace,
            },
          });
        },
        error: () => {
          this.failed.set(true);
          this.loading.set(false);
          this.seo.setMeta({
            title: 'Мемориальный архив',
            description: 'Материалы архива временно не удалось загрузить.',
            canonicalUrl: this.seo.absoluteUrl('/memorial'),
            robots: 'noindex, nofollow',
          });
        },
      });
  }

  protected formatBirthDate(value: string): string {
    const [year, month, day] = value.split('-').map(Number);
    const months = [
      'января', 'февраля', 'марта', 'апреля', 'мая', 'июня',
      'июля', 'августа', 'сентября', 'октября', 'ноября', 'декабря',
    ];
    if (!year || !month || !day || !months[month - 1]) {
      return value;
    }
    return `${day} ${months[month - 1]} ${year} года`;
  }

  protected mediaUrl(media: ArchiveMediaItemDto): string | null {
    return media.url.startsWith('https://') || media.url.startsWith('/') ? media.url : null;
  }
}
