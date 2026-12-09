import { useState } from 'react';
import { Button, TextField } from '@manoir-app/core-admin-ui-kit';
import { createTask, type TaskListSummary } from '../api';

interface AddTaskProps {
  lists: TaskListSummary[];
  /** The list preselected in the picker (the last one used, or the first). */
  defaultListId?: string;
  onAdded: () => void;
}

export function AddTask({ lists, defaultListId, onAdded }: AddTaskProps) {
  const [title, setTitle] = useState('');
  const [listId, setListId] = useState(defaultListId ?? lists[0]?.list.id ?? '');
  const [dueDate, setDueDate] = useState('');
  const [urgent, setUrgent] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function submit(event: React.FormEvent) {
    event.preventDefault();
    if (!title.trim() || !listId) return;
    setBusy(true);
    try {
      await createTask(listId, title, urgent, dueDate || undefined);
      setTitle('');
      setDueDate('');
      setUrgent(false);
      setError(null);
      onAdded();
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Impossible d’ajouter la tâche');
    } finally {
      setBusy(false);
    }
  }

  return (
    <form className="dl-add" onSubmit={submit}>
      <TextField
        aria-label="Nouvelle tâche"
        onChange={(event) => setTitle(event.target.value)}
        placeholder="Ajouter une tâche…"
        value={title}
      />
      <select aria-label="Liste" className="dl-select" onChange={(event) => setListId(event.target.value)} value={listId}>
        {lists.map(({ list }) => <option key={list.id} value={list.id}>{list.name}</option>)}
      </select>
      <input aria-label="Échéance" className="dl-select" onChange={(event) => setDueDate(event.target.value)} type="date" value={dueDate} />
      <label className="dl-add-urgent">
        <input checked={urgent} onChange={(event) => setUrgent(event.target.checked)} type="checkbox" /> Urgente
      </label>
      <Button disabled={!title.trim() || !listId} loading={busy} type="submit">Ajouter</Button>
      {error ? <div className="dl-error" role="alert">{error}</div> : null}
    </form>
  );
}
