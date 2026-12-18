import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { STATUS_TRANSITIONS, TicketDetails, TicketStatusName, statusToValue } from '../../../shared/interfaces/ticket.model';
import { TicketsService } from '../../../shared/services/tickets.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { getApiErrorMessage } from '../../../shared/utils/api-error';
import { PriorityLabelPipe } from '../../../shared/pipes/priority-label.pipe';
import { StatusLabelPipe } from '../../../shared/pipes/status-label.pipe';

@Component({
  imports: [RouterLink, DatePipe, ReactiveFormsModule, PriorityLabelPipe, StatusLabelPipe],
  templateUrl: './ticket-details.html',
  styleUrl: './ticket-details.css',
})
export class TicketDetailsPage implements OnInit {
  private route = inject(ActivatedRoute);
  private fb = inject(FormBuilder);
  private ticketsService = inject(TicketsService);
  private notifications = inject(NotificationService);

  ticketId = this.route.snapshot.paramMap.get('id') ?? '';
  ticket = signal<TicketDetails | null>(null);
  loading = signal(true);
  errorMessage = signal('');
  claiming = signal(false);
  changingStatus = signal(false);
  sendingComment = signal(false);

  // Список доступных статусов определяется текущим состоянием задачи.
  allowedTransitions = computed<TicketStatusName[]>(() => {
    const item = this.ticket();
    return item ? STATUS_TRANSITIONS[item.status] : [];
  });

  commentForm = this.fb.nonNullable.group({
    text: ['', [Validators.required, Validators.maxLength(2000)]],
  });

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    if (!this.ticketId) return;
    this.loading.set(true);
    this.errorMessage.set('');
    this.ticketsService.getById(this.ticketId).subscribe({
      next: ticket => {
        this.ticket.set(ticket);
        this.loading.set(false);
      },
      error: error => {
        this.errorMessage.set(getApiErrorMessage(error, 'Не удалось загрузить карточку задачи.'));
        this.loading.set(false);
      },
    });
  }

  claim(): void {
    this.claiming.set(true);
    this.ticketsService.claim(this.ticketId).subscribe({
      next: response => {
        this.notifications.success(response.message || 'Задача назначена вам.');
        this.claiming.set(false);
        this.load();
      },
      error: error => {
        this.notifications.error(getApiErrorMessage(error, 'Не удалось взять задачу.'));
        this.claiming.set(false);
      },
    });
  }

  changeStatus(status: TicketStatusName): void {
    this.changingStatus.set(true);
    this.ticketsService.changeStatus(this.ticketId, statusToValue(status)).subscribe({
      next: response => {
        this.notifications.success(response.message || 'Статус обновлён.');
        this.changingStatus.set(false);
        this.load();
      },
      error: error => {
        this.notifications.error(getApiErrorMessage(error, 'Не удалось изменить статус.'));
        this.changingStatus.set(false);
      },
    });
  }

  // Комментарий отправляется только после проверки обязательного текста.
  addComment(): void {
    if (this.commentForm.invalid) {
      this.commentForm.markAllAsTouched();
      return;
    }

    this.sendingComment.set(true);
    const text = this.commentForm.controls.text.value.trim();
    this.ticketsService.addComment(this.ticketId, text).subscribe({
      next: response => {
        this.commentForm.reset({ text: '' });
        this.notifications.success(response.message || 'Комментарий добавлен.');
        this.sendingComment.set(false);
        this.load();
      },
      error: error => {
        this.notifications.error(getApiErrorMessage(error, 'Не удалось добавить комментарий.'));
        this.sendingComment.set(false);
      },
    });
  }

  historyTitle(eventType: string): string {
    const titles: Record<string, string> = {
      Created: 'Задача создана',
      Claimed: 'Назначен исполнитель',
      StatusChanged: 'Изменён статус',
      CommentAdded: 'Добавлен комментарий',
      PriorityChanged: 'Изменён приоритет',
    };
    return titles[eventType] ?? 'Изменение задачи';
  }

  historyDescription(entry: TicketDetails['history'][number]): string {
    if (entry.eventType === 'StatusChanged') return `${entry.oldValue ?? '—'} → ${entry.newValue ?? '—'}`;
    if (entry.eventType === 'Claimed') return 'Задача взята в работу';
    if (entry.eventType === 'CommentAdded') return entry.newValue ?? 'Добавлен комментарий';
    if (entry.eventType === 'PriorityChanged') return `${entry.oldValue ?? '—'} → ${entry.newValue ?? '—'}`;
    return entry.newValue ?? '';
  }
}
