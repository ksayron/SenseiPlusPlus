export type AgentAccount = 'Work' | 'Personal';

export interface Profile {
  signedIn: boolean;
  issuer: string | null;
  ownerId: string | null;
  displayName: string | null;
}

export interface State {
  workspaceRoots: string[];
  activeAccount?: AgentAccount | null;
  workSupported?: boolean;
  workProfile?: Profile | null;
  profile: Profile;
}

export function activeProfile(state: State): { account: AgentAccount; profile: Profile } | null {
  // Only older agents omit the field. Explicit null must not fall back to a
  // link that is still stored but is no longer the active sign-in.
  const account = state.activeAccount === undefined ? state.workProfile?.signedIn ? 'Work' :
    state.profile.signedIn ? 'Personal' : null : state.activeAccount;
  const profile = account === 'Work' ? state.workProfile : account === 'Personal' ? state.profile : null;
  return account && profile?.signedIn ? { account, profile } : null;
}
