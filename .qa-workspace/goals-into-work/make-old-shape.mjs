// QA helper: turn a copy of a current backlog.db into the shape a build from before
// ADR 0075 left behind — goals in goals_goals / goals_impediments, no work_goal /
// work_impediment, and no stamp for their owners — so the next open must migrate it.
// Usage: node make-old-shape.mjs <live backlog.db> <target backlog.db>
import { DatabaseSync } from 'node:sqlite';
import { rmSync, existsSync } from 'node:fs';
const [src, dst] = process.argv.slice(2);
if (existsSync(dst)) rmSync(dst);
const live = new DatabaseSync(src, { readOnly: true });
live.exec(`VACUUM INTO '${dst.replaceAll("'", "''")}'`);
live.close();
const db = new DatabaseSync(dst);
const cols = 'id TEXT PRIMARY KEY NOT NULL, document TEXT NOT NULL, created_at TEXT NOT NULL, updated_at TEXT NOT NULL';
db.exec(`CREATE TABLE goals_goals (${cols}); INSERT INTO goals_goals SELECT id, document, created_at, updated_at FROM work_goal;`);
db.exec(`CREATE TABLE goals_impediments (${cols}); INSERT INTO goals_impediments SELECT id, document, created_at, updated_at FROM work_impediment;`);
// The journal triggers name the new tables; drop them with the tables.
for (const { name } of db.prepare(`SELECT name FROM sqlite_master WHERE type='trigger' AND (tbl_name IN ('work_goal','work_impediment'))`).all())
  db.exec(`DROP TRIGGER "${name}"`);
db.exec('DROP TABLE work_goal; DROP TABLE work_impediment;');
db.exec(`DELETE FROM schema_stamps WHERE owner IN ('work_goal','work_impediment','journal:work_goal','journal:work_impediment')`);
const count = t => db.prepare(`SELECT count(*) AS n FROM ${t}`).get().n;
console.log(JSON.stringify({
  goals_goals: count('goals_goals'),
  goals_impediments: count('goals_impediments'),
  tables: db.prepare(`SELECT name FROM sqlite_master WHERE type='table' AND name LIKE '%goal%' OR name LIKE '%impediment%'`).all().map(r => r.name),
  stamps: db.prepare(`SELECT owner FROM schema_stamps WHERE owner LIKE '%goal%' OR owner LIKE '%impediment%'`).all().map(r => r.owner),
}));
db.close();
