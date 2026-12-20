// Pass an argv array instead of interpolating a shell command. The agent
// chooses the authenticated account from its protected state.
export function agentUiArgs(root: string, testing: boolean, env: NodeJS.ProcessEnv): string[] {
  const args = testing && env.SENSEI_TEST_STATE ? ['--state-dir', env.SENSEI_TEST_STATE] : [];
  args.push('ui', '--repository', root, '--exact-repository');
  if (testing && env.SENSEI_TEST_UI === 'headless') args.push('--no-browser');
  return args;
}
