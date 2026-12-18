export type AccountStatus = 'PendingVerification' | 'Active' | 'Rejected' | 'Blocked';
export type SystemRole = 'None' | 'RootAdministrator';
export type GroupRole = 'Member' | 'Administrator';

export interface UserGroup {
  groupId: string;
  groupName: string;
  role: GroupRole;
}

export interface UserProfile {
  id: string;
  email: string;
  firstName: string;
  lastName: string;
  accountStatus: AccountStatus;
  systemRole: SystemRole;
  groups: UserGroup[];
}

export interface LoginRequest {
  email: string;
  password: string;
}

export interface RegisterRequest {
  email: string;
  password: string;
  firstName: string;
  lastName: string;
}

export interface RegistrationStatus {
  allowPublicRegistration: boolean;
}
