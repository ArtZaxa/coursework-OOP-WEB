export interface GroupInvitation {
  invitationId: string;
  groupId: string;
  groupName: string;
  invitedByName: string;
  createdAt: string;
}

export interface InviteUserRequest {
  email: string;
}
