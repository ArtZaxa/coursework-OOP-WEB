import { Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { WorkGroup } from '../../../shared/interfaces/group.model';
import { GroupsService } from '../../../shared/services/groups.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { getApiErrorMessage } from '../../../shared/utils/api-error';

@Component({
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './group-list.html',
  styleUrl: './group-list.css',
})
export class GroupListPage implements OnInit {
  private fb = inject(FormBuilder);
  private groupsService = inject(GroupsService);
  private notifications = inject(NotificationService);

  groups = signal<WorkGroup[]>([]);
  loading = signal(true);
  creating = signal(false);
  showCreate = signal(false);
  errorMessage = signal('');

  // Форма содержит название группы и необязательное описание.
  form = this.fb.nonNullable.group({
    name: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(120)]],
    description: ['', Validators.maxLength(500)],
  });

  ngOnInit(): void {
    this.load();
  }

  toggleCreate(): void {
    this.showCreate.update(value => !value);
  }

  load(): void {
    this.loading.set(true);
    this.errorMessage.set('');
    this.groupsService.getMine().subscribe({
      next: groups => {
        this.groups.set(groups);
        this.loading.set(false);
      },
      error: error => {
        this.errorMessage.set(getApiErrorMessage(error));
        this.loading.set(false);
      },
    });
  }

  // После успешного создания форма очищается, а список групп загружается повторно.
  create(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.creating.set(true);
    const values = this.form.getRawValue();
    this.groupsService.create({
      name: values.name.trim(),
      description: values.description.trim(),
    }).subscribe({
      next: response => {
        this.notifications.success(response.message || 'Группа создана.');
        this.form.reset({ name: '', description: '' });
        this.showCreate.set(false);
        this.creating.set(false);
        this.load();
      },
      error: error => {
        this.notifications.error(getApiErrorMessage(error, 'Не удалось создать группу.'));
        this.creating.set(false);
      },
    });
  }
  getRandomAngle(): string {
  const angle = (Math.random() * 8 - 5).toFixed(2);
  return `${angle}deg`;
}
}
