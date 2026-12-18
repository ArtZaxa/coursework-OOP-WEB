import { inject } from '@angular/core';
import { CanActivateChildFn, Router, UrlTree } from '@angular/router';
import { AuthService } from '../services/auth.service';

// Перед открытием защищённой страницы проверяем cookie-сессию через API.
// Если сессия действительна, сохраняем профиль и проверяем системную роль.
function checkAccess(rootOnly: boolean): Promise<boolean | UrlTree> {
  const auth = inject(AuthService);
  const router = inject(Router);

  return new Promise<boolean | UrlTree>(resolve => {
    auth.getProfile().subscribe({
      next: user => {
        if (user.accountStatus !== 'Active') {
          auth.setUser(null);
          resolve(router.createUrlTree(['/login']));
          return;
        }

        auth.setUser(user);
        const isRoot = user.systemRole === 'RootAdministrator';
        if (rootOnly !== isRoot) {
          resolve(router.createUrlTree([isRoot ? '/root/registrations' : '/dashboard/overview']));
          return;
        }

        resolve(true);
      },
      error: () => {
        auth.setUser(null);
        resolve(router.createUrlTree(['/login']));
      },
    });
  });
}

// Guard применяется ко всем вложенным страницам соответствующего раздела.
export const userGuard: CanActivateChildFn = () => checkAccess(false);
export const rootGuard: CanActivateChildFn = () => checkAccess(true);
