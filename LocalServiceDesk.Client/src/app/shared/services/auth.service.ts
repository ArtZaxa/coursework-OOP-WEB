import { Service, inject, signal } from '@angular/core';
import { switchMap } from 'rxjs';
import { HttpService } from './http.service';
import { LoginRequest, RegisterRequest, RegistrationStatus, UserProfile } from '../interfaces/user.model';

// Сервис содержит HTTP-операции одного функционального раздела приложения.
@Service()
export class AuthService {
  private http = inject(HttpService);

  // Профиль хранится только в памяти приложения. Сам токен находится в HttpOnly cookie.
  currentUser = signal<UserProfile | null>(null);

  // Получает признак доступности публичной регистрации.
  getRegistrationStatus() {
    return this.http.get<RegistrationStatus>('/auth/registration-status');
  }

  // После успешного входа загружается профиль из серверной cookie-сессии.
  login(data: LoginRequest) {
    return this.http.post<{ message: string }>('/auth/login', data).pipe(
      switchMap(() => this.http.get<UserProfile>('/auth/me'))
    );
  }

  register(data: RegisterRequest) {
    return this.http.post<{ message: string }>('/auth/register', data);
  }

  getProfile() {
    return this.http.get<UserProfile>('/auth/me');
  }

  setUser(user: UserProfile | null): void {
    this.currentUser.set(user);
  }

  // Сервер удаляет cookie-сессию; клиент не хранит токен авторизации отдельно.
  logout() {
    return this.http.post<{ message: string }>('/auth/logout', {});
  }
}
