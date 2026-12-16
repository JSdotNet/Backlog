// Tests for comment-blocks.mjs, run with `node --test "tools/devbook/*.test.mjs"`.

import { test } from 'node:test';
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdtemp, mkdir, writeFile, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { commentLines, parseArguments, xmlDocRuns } from './comment-blocks.mjs';

const SCRIPT = join(dirname(fileURLToPath(import.meta.url)), 'comment-blocks.mjs');

test('runs of /// lines are counted, and a plain // or a code line ends one', () => {
    const source = ['/// a', '/// b', '/// c', 'class A {}', '    /// d', '// e', '/// f', '/// g'].join('\n');
    assert.deepEqual(xmlDocRuns(source), [
        { line: 1, length: 3 }, { line: 5, length: 1 }, { line: 7, length: 2 }
    ]);
});

test('comment lines are //, ///, /* */, * and @* *@, and code lines are not', () => {
    const source = ['// a', 'var x = 1; // trailing', '/* b', 'inside', '*/', ' * c', '@* d', 'e *@', '<p>f</p>'].join('\n');
    assert.deepEqual(commentLines(source).map((comment) => comment.line), [1, 3, 4, 5, 6, 7, 8]);
});

test('the command prints long runs and, with --history, the lines that narrate history', async () => {
    const root = await mkdtemp(join(tmpdir(), 'comment-blocks-'));
    try {
        const file = join(root, 'src', 'A.cs');
        await mkdir(dirname(file), { recursive: true });
        await writeFile(file, ['/// one', '/// two', '/// three', 'class A {', '    // This used to be a list.', '    // Current.', '}'].join('\n'));
        await writeFile(join(root, 'src', 'skip.txt'), '/// a\n/// b\n/// c\n');

        const plain = spawnSync(process.execPath, [SCRIPT, '--min-lines', '3', 'src'], { cwd: root, encoding: 'utf8' });
        assert.equal(plain.status, 0, plain.stderr);
        assert.equal(plain.stdout.trim(), 'src/A.cs:1:3');

        const history = spawnSync(process.execPath, [SCRIPT, '--min-lines', '4', '--history', 'src/A.cs'], { cwd: root, encoding: 'utf8' });
        assert.equal(history.stdout.trim(), 'src/A.cs:5');
    } finally {
        await rm(root, { recursive: true, force: true });
    }
});

test('a missing or bad --min-lines, or no path, is refused', () => {
    assert.ok(parseArguments(['src']).error);
    assert.ok(parseArguments(['--min-lines', 'x', 'src']).error);
    assert.ok(parseArguments(['--min-lines', '3']).error);
    assert.deepEqual(parseArguments(['--history', '--min-lines', '3', 'a', 'b']), { paths: ['a', 'b'], minLines: 3, history: true });
    assert.equal(spawnSync(process.execPath, [SCRIPT, 'src'], { encoding: 'utf8' }).status, 2);
});
