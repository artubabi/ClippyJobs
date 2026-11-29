export type ChatRole = 'user' | 'assistant';
export type SourceKind = 'doc' | 'page';
export type LimitReached = 'turns' | 'budget' | 'timeout';

export interface AssistantSource {
  kind: SourceKind;
  label: string;
  target: string;
}

export interface ChatRequest {
  messages: { role: ChatRole; content: string }[];
  language: string;
}

export interface ChatResponse {
  answer: string;
  sources: AssistantSource[];
  limit: LimitReached | null;
}

export interface ChatEntry {
  id: number;
  role: ChatRole;
  content: string;
  sources: AssistantSource[];
  limit: LimitReached | null;
}

export interface ChatError {
  key: string;
  params: Record<string, number>;
  /** Points to the agent status on the dashboard. */
  showAgentStatus: boolean;
}

/** The API's limits of one request (arc42 5.2.12). */
export const MAX_MESSAGES = 20;
export const MAX_MESSAGE_LENGTH = 2000;

const GUID = '[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}';

/** The recruiter routes a page source may open. The agent checks the same list (arc42 5.3). */
export const PAGE_ROUTES = [
  '/recruiter',
  '/recruiter/job-postings',
  `/recruiter/job-postings/${GUID}`,
  `/recruiter/pipeline(\\?posting=${GUID}(&application=${GUID})?)?`,
  `/recruiter/screening(\\?posting=${GUID})?`,
  `/recruiter/screening/runs/${GUID}`,
  '/recruiter/fairness-audits',
  `/recruiter/fairness-audits/${GUID}`,
].map((pattern) => new RegExp(`^${pattern}$`));

export function isAllowedPage(target: string) {
  return PAGE_ROUTES.some((route) => route.test(target));
}

/** Example questions per area of the assistant, as translation keys under `assistant.examples`. */
export const EXAMPLE_AREAS = [
  { area: 'system', questions: ['assessed', 'reject'] },
  { area: 'overview', questions: ['waiting', 'attention'] },
  { area: 'application', questions: ['score', 'history'] },
  { area: 'runs', questions: ['lastRun', 'budget'] },
  { area: 'fairness', questions: ['latestAudit', 'testPower'] },
  { area: 'troubleshooting', questions: ['startDisabled', 'tooMany'] },
] as const;
