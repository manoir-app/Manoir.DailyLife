import { useState } from 'react';
import { deleteTask, updateTask, type TaskView } from '../api';
import { formatDue, sourceColors, sourceLabels } from './labels';

interface TaskRowProps {
  view: TaskView;
  today: string;
  showList?: boolean;
  onChanged: () => void;
}

export function TaskRow({ view, today, showList = false, onChanged }: TaskRowProps) {
  const { task } = view;
  const [busy, setBusy] = useState(false);
  const done = task.status === 'completed';
  const due = formatDue(task.dueDate, today);

  async function run(action: () => Promise<unknown>) {
    setBusy(true);
    try {
      await action();
      onChanged();
    } finally {
      setBusy(false);
    }
  }

  return (
    <li className={`dl-task${done ? ' is-done' : ''}`}>
      <input
        aria-label={done ? `Rouvrir « ${task.title} »` : `Terminer « ${task.title} »`}
        checked={done}
        className="dl-task-check"
        disabled={busy}
        onChange={() => run(() => updateTask(task.id, { completed: !done }))}
        type="checkbox"
      />
      <div className="dl-task-body">
        <div className="dl-task-title">{task.title}</div>
        <div className="dl-task-meta">
          {showList ? <span>{view.listName}</span> : null}
          {due ? <span className={view.overdue ? 'dl-late' : undefined}>{due}</span> : null}
          {task.notes ? <span className="dl-task-notes">{task.notes}</span> : null}
        </div>
      </div>
      {view.source !== 'local' ? (
        <span className="dl-source" style={{ ['--dl-source' as string]: sourceColors[view.source] }}>
          {sourceLabels[view.source]}
        </span>
      ) : null}
      <button
        aria-label={task.urgent ? 'Retirer l’urgence' : 'Marquer comme urgente'}
        aria-pressed={task.urgent}
        className={`dl-urgent${task.urgent ? ' is-on' : ''}`}
        disabled={busy}
        onClick={() => run(() => updateTask(task.id, { urgent: !task.urgent }))}
        title={task.urgent ? 'Urgente' : 'Marquer comme urgente'}
        type="button"
      >
        !
      </button>
      <button
        aria-label={`Supprimer « ${task.title} »`}
        className="dl-task-delete"
        disabled={busy}
        onClick={() => run(() => deleteTask(task.id))}
        title="Supprimer"
        type="button"
      >
        ×
      </button>
    </li>
  );
}
