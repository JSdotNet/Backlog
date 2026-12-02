// QA helper: what the first open left in an upgraded backlog.db.
// Usage: node read-upgrade-db.mjs <backlog.db>
import { DatabaseSync } from 'node:sqlite';
const db = new DatabaseSync(process.argv[2], { readOnly: true });
const all = s => db.prepare(s).all();
const n = t => db.prepare(`SELECT count(*) AS n FROM ${t}`).get().n;
console.log(JSON.stringify({
  tables: all(`SELECT name FROM sqlite_master WHERE type='table' AND (name LIKE '%goal%' OR name LIKE '%impediment%')`).map(r => r.name),
  work_goal: n('work_goal'), work_impediment: n('work_impediment'),
  goals_goals_kept_unread: n('goals_goals'), goals_impediments_kept_unread: n('goals_impediments'),
  stamps: all(`SELECT owner FROM schema_stamps WHERE owner LIKE '%goal%' OR owner LIKE '%impediment%'`).map(r => r.owner),
}, null, 1));
