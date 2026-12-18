import { Component, computed, inject, signal } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from '../../shared/services/auth.service';
import { InitialsPipe } from '../../shared/pipes/initials.pipe';
import { NotificationService } from '../../shared/services/notification.service';
import { getApiErrorMessage } from '../../shared/utils/api-error';

@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, InitialsPipe],
  templateUrl: './app-layout.html',
  styleUrl: './app-layout.css',
})
export class AppLayoutComponent {
  private auth = inject(AuthService);
  private router = inject(Router);
  private notifications = inject(NotificationService);

  currentUser = this.auth.currentUser;
  menuOpen = signal(false);

  // Полное имя автоматически пересчитывается при изменении профиля пользователя.
  fullName = computed(() => {
    const user = this.currentUser();
    return user ? `${user.firstName} ${user.lastName}`.trim() : 'Пользователь';
  });

  toggleMenu(): void {
    this.menuOpen.update(value => !value);
  }

  closeMenu(): void {
    this.menuOpen.set(false);
  }

  // Выход завершает серверную сессию и очищает профиль в памяти приложения.
  logout(): void {
    this.auth.logout().subscribe({
      next: () => this.finishLogout(),
      error: error => {
        this.notifications.error(getApiErrorMessage(error, 'Не удалось завершить сессию.'));
        this.finishLogout();
      },
    });
  }

  private finishLogout(): void {
    this.auth.setUser(null);
    this.router.navigateByUrl('/login');
  }
}
