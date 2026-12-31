import { Routes } from '@angular/router';

export const routes: Routes = [
  {
    path: '',
    loadComponent: () => import('./pages/home/home.page').then((m) => m.HomePageComponent),
    data: { title: 'Литературная платформа и мемориальный архив' },
  },
  {
    path: 'memorial',
    loadComponent: () =>
      import('./pages/memorial/memorial.page').then((m) => m.MemorialPageComponent),
    data: { title: 'Мемориал Валерия Егоровича Свистунова' },
  },
  {
    path: 'catalog',
    loadComponent: () => import('./pages/catalog/catalog.page').then((m) => m.CatalogPageComponent),
    data: { title: 'Каталог произведений' },
  },
  {
    path: 'works/:slug',
    loadComponent: () =>
      import('./pages/work-detail/work-detail.page').then((m) => m.WorkDetailPageComponent),
    data: { title: 'Произведение' },
  },
  {
    path: 'works/:slug/part/:partSlug',
    loadComponent: () =>
      import('./pages/work-part/work-part.page').then((m) => m.WorkPartPageComponent),
    data: { title: 'Чтение произведения' },
  },
  {
    path: 'read/:workId',
    loadComponent: () => import('./pages/reader/reader.page').then((m) => m.ReaderPageComponent),
    data: { title: 'Читалка' },
  },
  {
    path: 'read/:workId/part/:partId',
    loadComponent: () => import('./pages/reader/reader.page').then((m) => m.ReaderPageComponent),
    data: { title: 'Читалка' },
  },
  {
    path: 'login',
    loadComponent: () =>
      import('./pages/auth-login/auth-login.page').then((m) => m.AuthLoginPageComponent),
    data: { title: 'Вход' },
  },
  {
    path: 'register',
    loadComponent: () =>
      import('./pages/auth-register/auth-register.page').then((m) => m.AuthRegisterPageComponent),
    data: { title: 'Регистрация' },
  },
  {
    path: 'forgot-password',
    loadComponent: () =>
      import('./pages/auth-forgot-password/auth-forgot-password.page').then(
        (m) => m.AuthForgotPasswordPageComponent,
      ),
    data: { title: 'Восстановление пароля' },
  },
  {
    path: 'reset-password',
    loadComponent: () =>
      import('./pages/auth-reset-password/auth-reset-password.page').then(
        (m) => m.AuthResetPasswordPageComponent,
      ),
    data: { title: 'Новый пароль' },
  },
  {
    path: 'confirm-email',
    loadComponent: () =>
      import('./pages/auth-confirm-email/auth-confirm-email.page').then(
        (m) => m.AuthConfirmEmailPageComponent,
      ),
    data: { title: 'Подтверждение email' },
  },
  {
    path: 'account/security',
    loadComponent: () =>
      import('./pages/account-security/account-security.page').then(
        (m) => m.AccountSecurityPageComponent,
      ),
    data: { title: 'Безопасность аккаунта' },
  },
  {
    path: 'library',
    loadComponent: () => import('./pages/library/library.page').then((m) => m.LibraryPageComponent),
    data: { title: 'Моя библиотека' },
  },
  {
    path: 'achievements',
    loadComponent: () =>
      import('./pages/achievements/achievements.page').then((m) => m.AchievementsPageComponent),
    data: { title: 'Достижения' },
  },
  {
    path: 'studio',
    loadComponent: () => import('./pages/studio/studio.page').then((m) => m.StudioPageComponent),
    data: { title: 'Студия автора' },
  },
  {
    path: 'studio/new',
    loadComponent: () =>
      import('./pages/studio-editor/studio-editor.page').then((m) => m.StudioEditorPageComponent),
    data: { title: 'Новое произведение' },
  },
  {
    path: 'studio/edit/:workId',
    loadComponent: () =>
      import('./pages/studio-editor/studio-editor.page').then((m) => m.StudioEditorPageComponent),
    data: { title: 'Редактирование произведения' },
  },
  {
    path: 'moderation',
    loadComponent: () =>
      import('./pages/moderation/moderation.page').then((m) => m.ModerationPageComponent),
    data: { title: 'Модерация' },
  },
  {
    path: 'copyright/new',
    loadComponent: () =>
      import('./pages/copyright-new/copyright-new.page').then((m) => m.CopyrightNewPageComponent),
    data: { title: 'Жалоба на нарушение прав' },
  },
  {
    path: 'copyright/case/:publicId',
    loadComponent: () =>
      import('./pages/copyright-case/copyright-case.page').then((m) => m.CopyrightCasePageComponent),
    data: { title: 'Дело о правах' },
  },
  {
    path: 'legal/:page',
    loadComponent: () => import('./pages/legal/legal.page').then((m) => m.LegalPageComponent),
    data: { title: 'Правовая информация' },
  },
  {
    path: '**',
    loadComponent: () =>
      import('./pages/not-found/not-found.page').then((m) => m.NotFoundPageComponent),
    data: { title: 'Страница не найдена' },
  },
];
