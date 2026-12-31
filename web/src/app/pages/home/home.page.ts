import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { HomeResponse } from '../../core/public-api/public-api.models';
import { PublicApiService } from '../../core/public-api/public-api.service';
import { SeoService } from '../../core/seo/seo.service';
import { RecommendationShelfComponent } from '../../features/recommendations/recommendation-shelf.component';
import { WorkCardComponent } from '../../shared/work-card/work-card.component';

@Component({
  selector: 'app-home-page',
  imports: [RouterLink, RecommendationShelfComponent, WorkCardComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './home.page.html',
  styleUrl: './home.page.css',
})
export class HomePageComponent {
  private readonly api = inject(PublicApiService);
  private readonly seo = inject(SeoService);
  protected readonly data = signal<HomeResponse | null>(null);
  protected readonly loading = signal(true);
  protected readonly failed = signal(false);

  constructor() {
    const destroyRef = inject(DestroyRef);
    destroyRef.onDestroy(() => this.seo.clearJsonLd());
    this.seo.setMeta({
      title: 'Литературная платформа',
      description: 'Стихи, поэмы, проза, сборники и книги. Открытые произведения доступны для чтения без регистрации.',
      canonicalUrl: this.seo.absoluteUrl('/'),
      robots: 'index, follow',
      jsonLd: {
        '@context': 'https://schema.org',
        '@type': 'WebSite',
        name: 'Memorial',
        url: this.seo.absoluteUrl('/'),
        inLanguage: 'ru',
      },
    });
    this.api
      .getHome()
      .pipe(takeUntilDestroyed())
      .subscribe({
        next: (data) => {
          this.data.set(data);
          this.loading.set(false);
        },
        error: () => {
          this.failed.set(true);
          this.loading.set(false);
          this.seo.setMeta({
            title: 'Литературная платформа',
            description: 'Литературная платформа Memorial. Каталог временно недоступен.',
            canonicalUrl: this.seo.absoluteUrl('/'),
            robots: 'noindex, nofollow',
          });
        },
      });
  }
}
