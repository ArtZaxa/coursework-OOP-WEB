import { Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { WorkGroup } from '../../../shared/interfaces/group.model';
import { TicketPriority } from '../../../shared/interfaces/ticket.model';
import { GroupsService } from '../../../shared/services/groups.service';
import { TicketsService } from '../../../shared/services/tickets.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { getApiErrorMessage } from '../../../shared/utils/api-error';

@Component({
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './ticket-create.html',
  styleUrl: './ticket-create.css',
})
export class TicketCreatePage implements OnInit {
  private fb = inject(FormBuilder);
  private route = inject(ActivatedRoute);
  private router = inject(Router);
  private groupsService = inject(GroupsService);
  private ticketsService = inject(TicketsService);
  private notifications = inject(NotificationService);

  TicketPriority = TicketPriority;
  groupId = this.route.snapshot.paramMap.get('groupId') ?? '';
  group = signal<WorkGroup | null>(null);
  loadingGroup = signal(true);
  saving = signal(false);
  errorMessage = signal('');

  // Поля задачи проверяются до отправки данных на сервер.
  form = this.fb.nonNullable.group({
    title: ['', [Validators.required, Validators.minLength(3), Validators.maxLength(160)]],
    description: ['', [Validators.required, Validators.maxLength(4000)]],
    priority: [TicketPriority.Medium],
  });

  ngOnInit(): void {
    this.groupsService.getMine().subscribe({
      next: groups => {
        this.group.set(groups.find(item => item.id === this.groupId) ?? null);
        this.loadingGroup.set(false);
      },
      error: error => {
        this.errorMessage.set(getApiErrorMessage(error));
        this.loadingGroup.set(false);
      },
    });
  }

  // После создания выполняется переход к карточке новой задачи.
  submit(): void {
    if (this.form.invalid || !this.groupId) {
      this.form.markAllAsTouched();
      return;
    }

    this.saving.set(true);
    this.errorMessage.set('');
    this.ticketsService.create({ groupId: this.groupId, ...this.form.getRawValue() }).subscribe({
      next: result => {
        this.notifications.success(`Задача ${result.ticketNumber} создана.`);
        this.saving.set(false);
        this.router.navigate(['/dashboard/tickets', result.ticketId]);
      },
      error: error => {
        this.errorMessage.set(getApiErrorMessage(error, 'Не удалось создать задачу.'));
        this.saving.set(false);
      },
    });
  }
}
