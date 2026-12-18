import { GroupRole } from './user.model';

export interface WorkGroup {
  id: string;
  name: string;
  description: string;
  role: GroupRole;
}

export interface CreateGroupRequest {
  name: string;
  description: string;
}

export interface GroupDirectoryUser {
  userId: string;
  email: string;
  firstName: string;
  lastName: string;
}

export interface GroupMember extends GroupDirectoryUser {
  role: GroupRole;
}

export interface CreateGroupResponse {
  groupId: string;
  message: string;
}
