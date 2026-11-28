/** The agent status of `GET /agent-status` and of the dashboard's `agent` block (arc42 5.2.11). */
export type AgentStatus = 'Ready' | 'NotConfigured' | 'Unreachable';

/** How often a page that shows the agent status rechecks it while the browser tab is visible. */
export const AGENT_STATUS_REFRESH_MS = 30_000;

/** Screening can only start when the agent is ready. */
export function canScreen(status: AgentStatus) {
  return status === 'Ready';
}
