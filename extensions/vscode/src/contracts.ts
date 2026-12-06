export interface State {
  workspaceRoots: string[];
  workSupported?: boolean;
  workProfile?: State['profile'];
  profile: { signedIn: boolean; issuer: string | null; ownerId: string | null; displayName: string | null };
}
