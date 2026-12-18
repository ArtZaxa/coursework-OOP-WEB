import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { GroupMember, WorkGroup } from '../../../shared/interfaces/group.model';
import { AuthService } from '../../../shared/services/auth.service';
import { GroupsService } from '../../../shared/services/groups.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { getApiErrorMessage } from '../../../shared/utils/api-error';
import { InitialsPipe } from '../../../shared/pipes/initials.pipe';

@Component({
  imports: [RouterLink, InitialsPipe],
  templateUrl: './group-members.html',
  styleUrl: './group-members.css',
})
export class GroupMembersPage implements OnInit {
  private route = inject(ActivatedRoute);
  private router = inject(Router);
  private groupsService = inject(GroupsService);
  private auth = inject(AuthService);
  private notifications = inject(NotificationService);

  groupId = this.route.snapshot.paramMap.get('groupId') ?? '';
  currentUserId = computed(() => this.auth.currentUser()?.id ?? '');
  group = signal<WorkGroup | null>(null);
  members = signal<GroupMember[]>([]);
  loading = signal(true);
  processingId = signal<string | null>(null);
  errorMessage = signal('');

  adminCount(): number {
    return this.members().filter(member => member.role === 'Administrator').length;
  }

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.errorMessage.set('');
    this.groupsService.getMine().subscribe({
      next: groups => {
        this.group.set(groups.find(item => item.id === this.groupId) ?? null);
        this.groupsService.getMembers(this.groupId).subscribe({
          next: members => this.members.set(members),
          error: error => {
            this.errorMessage.set(getApiErrorMessage(error, 'Не удалось загрузить состав группы.'));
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

  promote(member: GroupMember): void {
    this.changeMember(member, 'promote');
  }

  demote(member: GroupMember): void {
    this.changeMember(member, 'demote');
  }

  remove(member: GroupMember): void {
    this.changeMember(member, 'remove');
  }

  // Общий метод выполняет одно из действий над участником и обновляет данные группы.
  private changeMember(member: GroupMember, action: 'promote' | 'demote' | 'remove'): void {
    this.processingId.set(member.userId);

    let request: ReturnType<GroupsService['promote']>;
    if (action === 'promote') request = this.groupsService.promote(this.groupId, member.userId);
    else if (action === 'demote') request = this.groupsService.demote(this.groupId, member.userId);
    else request = this.groupsService.remove(this.groupId, member.userId);

    request.subscribe({
      next: response => {
        this.notifications.success(response.message || 'Изменения сохранены.');
        this.processingId.set(null);

        if (action === 'demote' && member.userId === this.currentUserId()) {
          this.auth.getProfile().subscribe({
            next: user => {
              this.auth.setUser(user);
              this.router.navigate(['/dashboard/groups', this.groupId, 'board']);
            },
            error: () => this.router.navigate(['/dashboard/groups']),
          });
        } else {
          this.load();
        }
      },
      error: error => {
        this.notifications.error(getApiErrorMessage(error, 'Не удалось изменить состав группы.'));
        this.processingId.set(null);
      },
    });
  }
}
