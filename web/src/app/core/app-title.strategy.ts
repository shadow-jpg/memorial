import { Injectable, inject } from '@angular/core';
import { Title } from '@angular/platform-browser';
import { ActivatedRouteSnapshot, PRIMARY_OUTLET, RouterStateSnapshot, TitleStrategy } from '@angular/router';
import { SeoService } from './seo/seo.service';

export const DEFAULT_PAGE_TITLE = 'Memorial — литературный архив и каталог';

@Injectable()
export class AppTitleStrategy extends TitleStrategy {
  private readonly title = inject(Title);
  private readonly seo = inject(SeoService);

  override updateTitle(snapshot: RouterStateSnapshot): void {
    if (this.seo.hasMetadataFor(snapshot.url)) {
      return;
    }
    const routeTitle = this.buildTitle(snapshot) ?? this.findDataTitle(snapshot.root);
    this.title.setTitle(routeTitle ? `${routeTitle} — Memorial` : DEFAULT_PAGE_TITLE);
  }

  private findDataTitle(snapshot: ActivatedRouteSnapshot): string | undefined {
    const ownTitle = typeof snapshot.data['title'] === 'string' ? snapshot.data['title'] : undefined;
    const child = snapshot.children.find((route) => route.outlet === PRIMARY_OUTLET);
    return child ? (this.findDataTitle(child) ?? ownTitle) : ownTitle;
  }
}
