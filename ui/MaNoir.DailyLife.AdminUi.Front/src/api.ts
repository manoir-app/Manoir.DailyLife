import { getPublicBasePath } from './runtimeConfig';

export type DayPart = 'night' | 'morning' | 'afternoon' | 'evening';
export type TaskCategory = 'groceries' | 'work' | 'personal';
export type TaskSource = 'local' | 'azure_devops' | 'home_assistant';
export type TaskBucket = 'urgent' | 'overdue' | 'todo' | 'done';

/** Mirrors MaNoir.DailyLife.Contracts.Models.TodaySummary. */
export interface TodaySummary {
  date: string;
  localTime: string;
  dayPart: DayPart;
}

export interface TaskList {
  id: string;
  name: string;
  category: TaskCategory;
  source: TaskSource;
  position: number;
}

export interface TaskItem {
  id: string;
  listId: string;
  title: string;
  notes: string | null;
  status: 'open' | 'completed';
  urgent: boolean;
  dueDate: string | null;
  externalUrl: string | null;
}

export interface TaskView {
  task: TaskItem;
  listName: string;
  category: TaskCategory;
  source: TaskSource;
  bucket: TaskBucket;
  overdue: boolean;
}

export interface TaskCounts {
  open: number;
  urgent: number;
  overdue: number;
}

export interface TaskListSummary {
  list: TaskList;
  counts: TaskCounts;
}

export interface TasksOverview {
  today: string;
  counts: TaskCounts;
  tasks: TaskView[];
}

export interface TaskPatch {
  title?: string;
  notes?: string;
  urgent?: boolean;
  completed?: boolean;
  dueDate?: string;
  clearDueDate?: boolean;
}

// The DailyLife API is mounted on the same host as the Admin UI, under /v1.0/dailylife.
const apiBaseUrl = (
  import.meta.env.VITE_DAILYLIFE_API_URL
  ?? (import.meta.env.DEV ? '' : getPublicBasePath())
).replace(/\/$/, '');

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await fetch(`${apiBaseUrl}/v1.0/dailylife${path}`, {
    ...init,
    credentials: 'same-origin',
    headers: {
      Accept: 'application/json',
      ...(init?.body ? { 'Content-Type': 'application/json' } : {}),
    },
  });

  if (!response.ok) {
    let detail = `API ${response.status}`;
    try {
      const problem = await response.json() as { detail?: string };
      if (problem.detail) detail = problem.detail;
    } catch {
      // The body is not a problem document: keep the status.
    }
    throw new Error(detail);
  }

  return response.status === 204 ? (undefined as T) : response.json() as Promise<T>;
}

const json = (method: string, body: unknown): RequestInit => ({ method, body: JSON.stringify(body) });

export const getTodaySummary = (signal?: AbortSignal) => request<TodaySummary>('/today', { signal });

export const getTasksOverview = (signal?: AbortSignal) => request<TasksOverview>('/tasks/overview', { signal });

export const getLists = (signal?: AbortSignal) => request<TaskListSummary[]>('/lists', { signal });

export const createList = (name: string, category: TaskCategory) =>
  request<TaskList>('/lists', json('POST', { name, category }));

export const deleteList = (listId: string) => request<void>(`/lists/${listId}`, { method: 'DELETE' });

export interface TaskQuery {
  category?: TaskCategory;
  status?: 'open' | 'completed' | 'all';
  search?: string;
}

export function getTasks(query: TaskQuery, signal?: AbortSignal) {
  const params = new URLSearchParams();
  if (query.category) params.set('category', query.category);
  if (query.status) params.set('status', query.status);
  if (query.search) params.set('q', query.search);
  return request<TaskView[]>(`/tasks?${params.toString()}`, { signal });
}

export const createTask = (listId: string, title: string, urgent = false, dueDate?: string) =>
  request<TaskView>(`/lists/${listId}/tasks`, json('POST', { title, urgent, dueDate }));

export const updateTask = (taskId: string, patch: TaskPatch) =>
  request<TaskView>(`/tasks/${taskId}`, json('PATCH', patch));

export const deleteTask = (taskId: string) => request<void>(`/tasks/${taskId}`, { method: 'DELETE' });
