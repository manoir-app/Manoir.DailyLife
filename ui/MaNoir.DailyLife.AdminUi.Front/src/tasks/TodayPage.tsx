import { EmptyState, PageHeader, SectionTitle, StatStrip } from '@manoir-app/core-admin-ui-kit';
import { getLists, getTasksOverview, type TaskBucket, type TaskView } from '../api';
import { AddTask } from './AddTask';
import { bucketLabels } from './labels';
import { TaskRow } from './TaskRow';
import { useLoad } from './useLoad';

function formatToday() {
  const text = new Intl.DateTimeFormat('fr-FR', { weekday: 'long', day: 'numeric', month: 'long' }).format(new Date());
  return text.charAt(0).toUpperCase() + text.slice(1);
}

const shownBuckets: TaskBucket[] = ['urgent', 'overdue', 'todo'];

export function TodayPage() {
  const overview = useLoad((signal) => getTasksOverview(signal));
  const lists = useLoad((signal) => getLists(signal));

  const data = overview.data;
  const byBucket = (bucket: TaskBucket): TaskView[] => data?.tasks.filter((view) => view.bucket === bucket) ?? [];
  const refresh = () => { overview.reload(); lists.reload(); };

  return (
    <div className="dl-page">
      <PageHeader description={formatToday()} title="Aujourd’hui" variant="page" />

      {overview.error ? <div className="dl-error" role="alert">{overview.error}</div> : null}

      {data ? (
        <StatStrip
          items={[
            { id: 'open', label: 'À faire', value: data.counts.open },
            { id: 'urgent', label: 'Urgentes', value: data.counts.urgent, tone: data.counts.urgent > 0 ? 'accent' : 'default' },
            { id: 'overdue', label: 'En retard', value: data.counts.overdue, tone: data.counts.overdue > 0 ? 'accent' : 'default' },
          ]}
        />
      ) : null}

      {lists.data && lists.data.length > 0 ? <AddTask lists={lists.data} onAdded={refresh} /> : null}

      {data && lists.data && lists.data.length === 0 ? (
        <EmptyState
          description="Créez une première liste dans l’onglet « Listes » pour y ajouter des tâches."
          heading="Aucune liste pour le moment"
        />
      ) : null}

      {data && lists.data && lists.data.length > 0 && data.tasks.length === 0 ? (
        <EmptyState description="Rien à faire pour l’instant." heading="Tout est fait" />
      ) : null}

      {shownBuckets.map((bucket) => {
        const views = byBucket(bucket);
        if (views.length === 0 || !data) return null;
        return (
          <section aria-label={bucketLabels[bucket]} className="dl-group" key={bucket}>
            <SectionTitle heading={bucketLabels[bucket]} />
            <ul className="dl-tasks">
              {views.map((view) => <TaskRow key={view.task.id} onChanged={refresh} showList today={data.today} view={view} />)}
            </ul>
          </section>
        );
      })}
    </div>
  );
}
