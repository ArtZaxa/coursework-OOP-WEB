import { Component, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { GroupsService } from '../../../shared/services/groups.service';
import { WorkGroup } from '../../../shared/interfaces/group.model';
import { getApiErrorMessage } from '../../../shared/utils/api-error';

@Component({
  imports: [RouterLink],
  templateUrl: './group-settings.html',
  styleUrl: './group-settings.css',
})
export class GroupSettingsPage implements OnInit {
  private route = inject(ActivatedRoute);
  private groupsService = inject(GroupsService);

  groupId = this.route.snapshot.paramMap.get('groupId') ?? '';
  group = signal<WorkGroup | null>(null);
  errorMessage = signal('');

  // Настройки группы загружаются по идентификатору из адресной строки.
  ngOnInit(): void {
    this.groupsService.getMine().subscribe({
      next: groups => this.group.set(groups.find(item => item.id === this.groupId) ?? null),
      error: error => this.errorMessage.set(getApiErrorMessage(error)),
    });
  }
}
