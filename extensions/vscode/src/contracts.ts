export interface State {
  workspaceRoots: string[];
  profile: { signedIn: boolean; issuer: string | null; ownerId: string | null; displayName: string | null };
}
