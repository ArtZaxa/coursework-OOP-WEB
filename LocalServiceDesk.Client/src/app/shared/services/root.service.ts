import { Service, inject } from '@angular/core';
import { HttpService } from './http.service';
import { PendingRegistration } from '../interfaces/root.model';

// Сервис содержит HTTP-операции одного функционального раздела приложения.
@Service()
export class RootService {
  private http = inject(HttpService);

  getPendingRegistrations() {
    return this.http.get<PendingRegistration[]>('/root/registrations');
  }

  approve(userId: string) {
    return this.http.post<{ message: string }>(`/root/registrations/${userId}/approve`, {});
  }

  reject(userId: string) {
    return this.http.post<{ message: string }>(`/root/registrations/${userId}/reject`, {});
  }
}
