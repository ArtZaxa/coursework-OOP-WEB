import { Routes } from '@angular/router';
import { rootGuard, userGuard } from './shared/guards/auth.guard';
import { AppLayoutComponent } from './layout/app-layout/app-layout';
import { RootLayoutComponent } from './layout/root-layout/root-layout';
import { LoginPage } from './page/auth/login/login';
import { RegisterPage } from './page/auth/register/register';
import { DashboardPage } from './page/dashboard/dashboard';
import { GroupListPage } from './page/groups/group-list/group-list';
import { GroupBoardPage } from './page/groups/group-board/group-board';
import { GroupMembersPage } from './page/groups/group-members/group-members';
import { GroupInvitationsPage } from './page/groups/group-invitations/group-invitations';
import { GroupSettingsPage } from './page/groups/group-settings/group-settings';
import { InvitationsPage } from './page/invitations/invitations';
import { MyTasksPage } from './page/tickets/my-tasks/my-tasks';
import { TicketCreatePage } from './page/tickets/ticket-create/ticket-create';
import { TicketDetailsPage } from './page/tickets/ticket-details/ticket-details';
import { RootRegistrationsPage } from './page/root/root-registrations/root-registrations';
import { RootUsersPage } from './page/root/root-users/root-users';
import { RootSettingsPage } from './page/root/root-settings/root-settings';
import { NotFoundPage } from './page/not-found/not-found';

// Все адреса страниц собраны в одном месте. Вложенные страницы отображаются внутри layout.
export const routes: Routes = [
  { path: 'login', component: LoginPage },
  { path: 'register', component: RegisterPage },
  {
    path: 'dashboard',
    component: AppLayoutComponent,
    canActivateChild: [userGuard],
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'overview' },
      { path: 'overview', component: DashboardPage },
      { path: 'groups', component: GroupListPage },
      { path: 'groups/:groupId/board', component: GroupBoardPage },
      { path: 'groups/:groupId/tickets/new', component: TicketCreatePage },
      { path: 'groups/:groupId/members', component: GroupMembersPage },
      { path: 'groups/:groupId/invitations', component: GroupInvitationsPage },
      { path: 'groups/:groupId/settings', component: GroupSettingsPage },
      { path: 'tickets/:id', component: TicketDetailsPage },
      { path: 'my-tasks', component: MyTasksPage },
      { path: 'invitations', component: InvitationsPage },
    ],
  },
  {
    path: 'root',
    component: RootLayoutComponent,
    canActivateChild: [rootGuard],
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'registrations' },
      { path: 'registrations', component: RootRegistrationsPage },
      { path: 'users', component: RootUsersPage },
      { path: 'settings', component: RootSettingsPage },
    ],
  },
  { path: '', pathMatch: 'full', redirectTo: 'dashboard/overview' },
  { path: '**', component: NotFoundPage },
];
