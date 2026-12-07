import { useState } from 'react';
import { Button, EmptyState, InlineTabs, PageHeader, SearchInput, SectionTitle, StatusPill, TextField } from '@manoir-app/core-admin-ui-kit';
import { createList, deleteList, getLists, getTasks, type TaskCategory } from '../api';
import { categoryLabels, sourceLabels } from './labels';
import { TaskRow } from './TaskRow';
import { useLoad } from './useLoad';

type CategoryFilter = TaskCategory | 'all';
type StatusFilter = 'open' | 'completed';

const categoryTabs = [
  { id: 'all', label: 'Toutes' },
  ...(Object.keys(categoryLabels) as TaskCategory[]).map((id) => ({ id, label: categoryLabels[id] })),
];

export function ListsPage() {
  const [category, setCategory] = useState<CategoryFilter>('all');
  const [status, setStatus] = useState<StatusFilter>('open');
  const [search, setSearch] = useState('');
  const [newName, setNewName] = useState('');
  const [newCategory, setNewCategory] = useState<TaskCategory>('personal');
  const [error, setError] = useState<string | null>(null);

  const lists = useLoad((signal) => getLists(signal));
  const tasks = useLoad(
    (signal) => getTasks({ category: category === 'all' ? undefined : category, status, search: search || undefined }, signal),
    [category, status, search],
  );
  const today = new Date().toLocaleDateString('sv-SE'); // yyyy-MM-dd, in the browser's time zone.

  const refresh = () => { lists.reload(); tasks.reload(); };

  async function addList(event: React.FormEvent) {
    event.preventDefault();
    if (!newName.trim()) return;
    try {
      await createList(newName, newCategory);
      setNewName('');
      setError(null);
      refresh();
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Impossible de créer la liste');
    }
  }

  async function removeList(listId: string) {
    try {
      await deleteList(listId);
      refresh();
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Impossible de supprimer la liste');
    }
  }

  const visibleLists = (lists.data ?? []).filter(({ list }) => category === 'all' || list.category === category);

  return (
    <div className="dl-page">
      <PageHeader description="Vos listes et toutes vos tâches, par catégorie." title="Listes" variant="page" />

      {error || lists.error || tasks.error ? <div className="dl-error" role="alert">{error ?? lists.error ?? tasks.error}</div> : null}

      <div className="dl-filters">
        <InlineTabs
          aria-label="Catégorie"
          items={categoryTabs.map((tab) => ({ ...tab, onSelect: () => setCategory(tab.id as CategoryFilter) }))}
          onValueChange={(value) => setCategory(value as CategoryFilter)}
          value={category}
          variant="pill"
        />
        <InlineTabs
          aria-label="Statut"
          items={[{ id: 'open', label: 'Ouvertes' }, { id: 'completed', label: 'Terminées' }]}
          onValueChange={(value) => setStatus(value as StatusFilter)}
          value={status}
          variant="pill"
        />
        <SearchInput aria-label="Rechercher une tâche" onChange={(event) => setSearch(event.target.value)} placeholder="Rechercher…" value={search} />
      </div>

      <section aria-label="Mes listes" className="dl-group">
        <SectionTitle heading="Mes listes" />
        {visibleLists.length === 0 && lists.data ? (
          <EmptyState description="Créez une liste ci-dessous." heading="Aucune liste dans cette catégorie" />
        ) : null}
        <ul className="dl-lists">
          {visibleLists.map(({ list, counts }) => (
            <li className="dl-list-chip" key={list.id}>
              <span className="dl-list-name">{list.name}</span>
              <StatusPill tone="neutral">{categoryLabels[list.category]}</StatusPill>
              {list.source !== 'local' ? <StatusPill tone="accent">{sourceLabels[list.source]}</StatusPill> : null}
              <span className="dl-list-count">{counts.open} à faire{counts.overdue > 0 ? ` · ${counts.overdue} en retard` : ''}</span>
              {list.source === 'local' ? (
                <button aria-label={`Supprimer la liste « ${list.name} »`} className="dl-task-delete" onClick={() => removeList(list.id)} title="Supprimer la liste" type="button">×</button>
              ) : null}
            </li>
          ))}
        </ul>
        <form className="dl-add" onSubmit={addList}>
          <TextField aria-label="Nom de la nouvelle liste" onChange={(event) => setNewName(event.target.value)} placeholder="Nouvelle liste…" value={newName} />
          <select aria-label="Catégorie de la liste" className="dl-select" onChange={(event) => setNewCategory(event.target.value as TaskCategory)} value={newCategory}>
            {(Object.keys(categoryLabels) as TaskCategory[]).map((id) => <option key={id} value={id}>{categoryLabels[id]}</option>)}
          </select>
          <Button disabled={!newName.trim()} type="submit">Créer</Button>
        </form>
      </section>

      <section aria-label="Tâches" className="dl-group">
        <SectionTitle heading={status === 'open' ? 'Tâches ouvertes' : 'Tâches terminées'} />
        {tasks.data && tasks.data.length === 0 ? <EmptyState heading="Aucune tâche" /> : null}
        <ul className="dl-tasks">
          {(tasks.data ?? []).map((view) => <TaskRow key={view.task.id} onChanged={refresh} showList today={today} view={view} />)}
        </ul>
      </section>
    </div>
  );
}
