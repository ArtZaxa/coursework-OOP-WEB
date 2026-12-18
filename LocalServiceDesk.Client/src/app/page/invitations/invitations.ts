import { Component, OnInit, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { GroupInvitation } from '../../shared/interfaces/invitation.model';
import { AuthService } from '../../shared/services/auth.service';
import { InvitationsService } from '../../shared/services/invitations.service';
import { NotificationService } from '../../shared/services/notification.service';
import { getApiErrorMessage } from '../../shared/utils/api-error';

@Component({
  imports: [DatePipe, RouterLink],
  templateUrl: './invitations.html',
  styleUrl: './invitations.css',
})
export class InvitationsPage implements OnInit {
  private invitationsService = inject(InvitationsService);
  private auth = inject(AuthService);
  private notifications = inject(NotificationService);

  invitations = signal<GroupInvitation[]>([]);
  loading = signal(true);
  processingId = signal<string | null>(null);
  errorMessage = signal('');

  ngOnInit(): void {
    this.load();
  }

  // Загружается список приглашений, адресованных текущему пользователю.
  load(): void {
    this.loading.set(true);
    this.errorMessage.set('');
    this.invitationsService.getMine().subscribe({
      next: invitations => {
        this.invitations.set(invitations);
        this.loading.set(false);
      },
      error: error => {
        this.errorMessage.set(getApiErrorMessage(error, 'Не удалось загрузить приглашения.'));
        this.loading.set(false);
      },
    });
  }

  // После принятия приглашения профиль обновляется, чтобы отобразить новое членство.
  accept(invite: GroupInvitation): void {
    this.processingId.set(invite.invitationId);
    this.invitationsService.accept(invite.invitationId).subscribe({
      next: response => {
        this.notifications.success(response.message || 'Вы вступили в группу.');
        this.auth.getProfile().subscribe({
          next: user => this.auth.setUser(user),
          error: () => this.auth.setUser(null),
        });
        this.processingId.set(null);
        this.load();
      },
      error: error => {
        this.notifications.error(getApiErrorMessage(error, 'Не удалось принять приглашение.'));
        this.processingId.set(null);
      },
    });
  }

  decline(invite: GroupInvitation): void {
    this.processingId.set(invite.invitationId);
    this.invitationsService.decline(invite.invitationId).subscribe({
      next: response => {
        this.notifications.info(response.message || 'Приглашение отклонено.');
        this.processingId.set(null);
        this.load();
      },
      error: error => {
        this.notifications.error(getApiErrorMessage(error, 'Не удалось отклонить приглашение.'));
        this.processingId.set(null);
      },
    });
  }
}
