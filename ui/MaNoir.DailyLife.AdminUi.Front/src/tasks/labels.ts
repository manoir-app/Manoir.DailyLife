import type { TaskBucket, TaskCategory, TaskSource } from '../api';

export const categoryLabels: Record<TaskCategory, string> = {
  groceries: 'Courses',
  work: 'Travail',
  personal: 'Perso',
};

export const sourceLabels: Record<TaskSource, string> = {
  local: 'Manoir',
  azure_devops: 'Azure DevOps',
  home_assistant: 'Home Assistant',
};

export const sourceColors: Record<TaskSource, string> = {
  local: 'var(--mn-src-manoir)',
  azure_devops: 'var(--mn-src-devops)',
  home_assistant: 'var(--mn-src-ha)',
};

export const bucketLabels: Record<TaskBucket, string> = {
  urgent: 'Urgentes',
  overdue: 'En retard',
  todo: 'À faire',
  done: 'Terminées',
};

const dayFormat = new Intl.DateTimeFormat('fr-FR', { weekday: 'short', day: 'numeric', month: 'short' });

/** "Aujourd’hui", "Demain", "Hier", or a short date, from a yyyy-MM-dd string and today's yyyy-MM-dd. */
export function formatDue(dueDate: string | null, today: string): string | null {
  if (!dueDate) return null;
  const toTime = (value: string) => new Date(`${value}T00:00:00`).getTime();
  const days = Math.round((toTime(dueDate) - toTime(today)) / 86_400_000);
  if (days === 0) return 'Aujourd’hui';
  if (days === 1) return 'Demain';
  if (days === -1) return 'Hier';
  return dayFormat.format(new Date(`${dueDate}T00:00:00`));
}
