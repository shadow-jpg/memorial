import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { setHttpStatus } from '../../core/http-status';
import { SeoService } from '../../core/seo/seo.service';

@Component({
  selector: 'app-not-found-page',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <header class="page-header">
      <span class="eyebrow">Ошибка 404</span>
      <h1>Страница не найдена</h1>
      <p class="lead">Запрошенный адрес не существует или произведение больше не доступно публично.</p>
    </header>

    <div class="cluster">
      <a class="btn btn-primary" routerLink="/">На главную</a>
      <a class="btn" routerLink="/catalog">Открыть каталог</a>
    </div>
  `,
})
export class NotFoundPageComponent {
  constructor() {
    const seo = inject(SeoService);
    setHttpStatus(404);
    seo.setMeta({
      title: 'Страница не найдена',
      description: 'Запрошенная страница не существует.',
      canonicalUrl: seo.absoluteUrl('/404'),
      robots: 'noindex, nofollow',
    });
  }
}
