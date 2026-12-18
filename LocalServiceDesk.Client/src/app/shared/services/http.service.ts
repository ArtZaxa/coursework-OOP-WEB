import { Service, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { switchMap } from 'rxjs';
import { environment } from '../../../environments/environment';

// Ответ сервера содержит одноразовый request-токен для защиты изменяющих запросов.
interface CsrfResponse {
  requestToken: string;
}

@Service()
export class HttpService {
  // HttpClient используется для всех запросов к ASP.NET Core API.
  private http = inject(HttpClient);
  private apiUrl = environment.apiUrl;

  // GET-запросы отправляются вместе с cookie текущей сессии.
  get<T>(path: string) {
    return this.http.get<T>(this.apiUrl + path, { withCredentials: true });
  }

  // Для изменения данных сначала запрашивается CSRF-токен, затем выполняется основной запрос.
  post<T>(path: string, data: unknown = {}) {
    return this.send<T>('POST', path, data);
  }

  patch<T>(path: string, data: unknown = {}) {
    return this.send<T>('PATCH', path, data);
  }

  delete<T>(path: string) {
    return this.send<T>('DELETE', path);
  }

  // Сначала запрашивается CSRF-токен, затем с cookie-сессией отправляется основной запрос.
  private send<T>(method: string, path: string, data?: unknown) {
    return this.http.get<CsrfResponse>(this.apiUrl + '/auth/csrf', { withCredentials: true }).pipe(
      switchMap(result => this.http.request<T>(method, this.apiUrl + path, {
        body: data,
        withCredentials: true,
        headers: { 'X-XSRF-TOKEN': result.requestToken },
      }))
    );
  }
}
