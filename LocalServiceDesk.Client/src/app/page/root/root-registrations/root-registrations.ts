import { Component, OnInit, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { PendingRegistration } from '../../../shared/interfaces/root.model';
import { RootService } from '../../../shared/services/root.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { getApiErrorMessage } from '../../../shared/utils/api-error';
import { InitialsPipe } from '../../../shared/pipes/initials.pipe';

@Component({
  imports: [DatePipe, InitialsPipe],
  templateUrl: './root-registrations.html',
  styleUrl: './root-registrations.css',
})
export class RootRegistrationsPage implements OnInit {
  private rootService = inject(RootService);
  private notifications = inject(NotificationService);

  registrations = signal<PendingRegistration[]>([]);
  loading = signal(true);
  processingId = signal<string | null>(null);
  errorMessage = signal('');

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.errorMessage.set('');
    this.rootService.getPendingRegistrations().subscribe({
      next: users => {
        this.registrations.set(users);
        this.loading.set(false);
      },
      error: error => {
        this.errorMessage.set(getApiErrorMessage(error, 'Не удалось получить список регистраций.'));
        this.loading.set(false);
      },
    });
  }

  approve(user: PendingRegistration): void {
    this.process(user, true);
  }

  reject(user: PendingRegistration): void {
    this.process(user, false);
  }

  // Одна функция обрабатывает подтверждение и отклонение заявки.
  private process(user: PendingRegistration, approve: boolean): void {
    this.processingId.set(user.id);
    const request = approve
      ? this.rootService.approve(user.id)
      : this.rootService.reject(user.id);

    request.subscribe({
      next: response => {
        this.notifications.success(response.message || (approve ? 'Аккаунт одобрен.' : 'В регистрации отказано.'));
        this.processingId.set(null);
        this.load();
      },
      error: error => {
        this.notifications.error(getApiErrorMessage(error, 'Не удалось обработать заявку.'));
        this.processingId.set(null);
      },
    });
  }
}
