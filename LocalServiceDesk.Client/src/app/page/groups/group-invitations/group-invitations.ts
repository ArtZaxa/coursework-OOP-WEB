import { Component, OnDestroy, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { GroupDirectoryUser, WorkGroup } from '../../../shared/interfaces/group.model';
import { GroupsService } from '../../../shared/services/groups.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { getApiErrorMessage } from '../../../shared/utils/api-error';

@Component({
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './group-invitations.html',
  styleUrl: './group-invitations.css',
})
export class GroupInvitationsPage implements OnInit, OnDestroy {
  private route = inject(ActivatedRoute);
  private fb = inject(FormBuilder);
  private groupsService = inject(GroupsService);
  private notifications = inject(NotificationService);

  groupId = this.route.snapshot.paramMap.get('groupId') ?? '';
  group = signal<WorkGroup | null>(null);
  sending = signal(false);
  errorMessage = signal('');
  submitted = signal(false);
  users = signal<GroupDirectoryUser[]>([]);
  loading = signal(false);
  directoryError = signal('');
  private timer?: ReturnType<typeof setTimeout>;
  private request?: { unsubscribe(): void };

  // Email проверяется до отправки приглашения участнику группы.
  form = this.fb.nonNullable.group({
    email: ['', [Validators.required, Validators.email, Validators.maxLength(254)]],
  });

  ngOnInit(): void {
    this.loadDirectory();
    this.groupsService.getMine().subscribe({
      next: groups => this.group.set(groups.find(item => item.id === this.groupId) ?? null),
      error: error => this.errorMessage.set(getApiErrorMessage(error)),
    });
  }

  // При новом вводе отменяем предыдущий запрос, чтобы старый ответ не заменил список.
  search(): void {
    this.errorMessage.set('');
    this.submitted.set(false);
    this.cancelSearch();
    this.loading.set(true);
    this.timer = setTimeout(() => this.loadDirectory(), 250);
  }

  loadDirectory(): void {
    this.cancelSearch();
    this.loading.set(true);
    this.directoryError.set('');
    this.request = this.groupsService.getDirectory(this.groupId, this.form.controls.email.value).subscribe({
      next: users => {
        this.users.set(users);
        this.loading.set(false);
      },
      error: error => {
        this.directoryError.set(getApiErrorMessage(error, 'Не удалось загрузить пользователей.'));
        this.loading.set(false);
      },
    });
  }

  // Выбор заполняет поле. Приглашение отправляется только после подтверждения.
  selectUser(user: GroupDirectoryUser): void {
    this.form.controls.email.setValue(user.email);
    this.errorMessage.set('');
    this.users.set([user]);
  }

  private cancelSearch(): void {
    clearTimeout(this.timer);
    this.request?.unsubscribe();
  }

  ngOnDestroy(): void {
    this.cancelSearch();
  }

  // Адрес нормализуется перед передачей в API.
  submit(): void {
    if (this.sending()) return;
    this.submitted.set(true);
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.errorMessage.set('');
    this.sending.set(true);
    const email = this.form.controls.email.value.trim().toLowerCase();
    this.groupsService.invite(this.groupId, email).subscribe({
      next: response => {
        this.notifications.success(response.message || 'Приглашение отправлено.');
        this.submitted.set(false);
        this.form.reset({ email: '' });
        this.loadDirectory();
        this.sending.set(false);
      },
      error: error => {
        this.errorMessage.set(getApiErrorMessage(error, 'Не удалось отправить приглашение.'));
        this.sending.set(false);
      },
    });
  }
}
