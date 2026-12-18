import { Component, OnInit, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { WorkGroup } from '../../../shared/interfaces/group.model';
import { TICKET_COLUMNS, TicketStatusName, TicketSummary } from '../../../shared/interfaces/ticket.model';
import { GroupsService } from '../../../shared/services/groups.service';
import { TicketsService } from '../../../shared/services/tickets.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { getApiErrorMessage } from '../../../shared/utils/api-error';
import { PriorityLabelPipe } from '../../../shared/pipes/priority-label.pipe';

@Component({
  imports: [RouterLink, DatePipe, PriorityLabelPipe],
  templateUrl: './group-board.html',
  styleUrl: './group-board.css',
})
export class GroupBoardPage implements OnInit {
  private route = inject(ActivatedRoute);
  private groupsService = inject(GroupsService);
  private ticketsService = inject(TicketsService);
  private notifications = inject(NotificationService);

  groupId = this.route.snapshot.paramMap.get('groupId') ?? '';
  columns = TICKET_COLUMNS;
  group = signal<WorkGroup | null>(null);
  tickets = signal<TicketSummary[]>([]);
  loading = signal(true);
  errorMessage = signal('');
  claimingId = signal<string | null>(null);

  ngOnInit(): void {
    this.load();
  }

  ticketsFor(status: TicketStatusName): TicketSummary[] {
    return this.tickets().filter(ticket => ticket.status === status);
  }

  ticketWord(count: number): string {
    const lastNumber = count % 10;
    const lastTwoNumbers = count % 100;
    if (lastNumber === 1 && lastTwoNumbers !== 11) return 'задача';
    if (lastNumber >= 2 && lastNumber <= 4 && (lastTwoNumbers < 12 || lastTwoNumbers > 14)) return 'задачи';
    return 'задач';
  }

  // Сначала определяется принадлежность пользователя к группе, затем загружается её доска.
  load(): void {
    if (!this.groupId) return;
    this.loading.set(true);
    this.errorMessage.set('');

    this.groupsService.getMine().subscribe({
      next: groups => {
        this.group.set(groups.find(item => item.id === this.groupId) ?? null);
        this.ticketsService.getGroupTickets(this.groupId).subscribe({
          next: tickets => this.tickets.set(tickets),
          error: error => {
            this.errorMessage.set(getApiErrorMessage(error, 'Не удалось загрузить задачи группы.'));
            this.loading.set(false);
          },
          complete: () => this.loading.set(false),
        });
      },
      error: error => {
        this.errorMessage.set(getApiErrorMessage(error, 'Не удалось загрузить группу.'));
        this.loading.set(false);
      },
    });
  }

  // Событие карточки отменяется, чтобы нажатие на кнопку не открывало задачу.
  claim(ticket: TicketSummary, event: Event): void {
    event.preventDefault();
    event.stopPropagation();
    this.claimingId.set(ticket.id);

    this.ticketsService.claim(ticket.id).subscribe({
      next: response => {
        this.notifications.success(response.message || 'Задача назначена вам.');
        this.claimingId.set(null);
        this.load();
      },
      error: error => {
        this.notifications.error(getApiErrorMessage(error, 'Не удалось взять задачу.'));
        this.claimingId.set(null);
      },
    });
  }
}
