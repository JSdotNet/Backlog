// Tests for comment-blocks.mjs, run with `node --test "tools/devbook/*.test.mjs"`.

import { test } from 'node:test';
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdtemp, mkdir, writeFile, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { commentLines, parseArguments, trailingComment, xmlDocRuns } from './comment-blocks.mjs';

const SCRIPT = join(dirname(fileURLToPath(import.meta.url)), 'comment-blocks.mjs');

test('runs of /// lines are counted, and a plain // or a code line ends one', () => {
    const source = ['/// a', '/// b', '/// c', 'class A {}', '    /// d', '// e', '/// f', '/// g'].join('\n');
    assert.deepEqual(xmlDocRuns(source), [
        { line: 1, length: 3 }, { line: 5, length: 1 }, { line: 7, length: 2 }
    ]);
});

test('comment lines are //, ///, /* */, * and @* *@, and code lines are not', () => {
    const source = ['// a', 'var x = 1; // trailing', '/* b', 'inside', '*/', ' * c', '@* d', 'e *@', '<p>f</p>'].join('\n');
    assert.deepEqual(commentLines(source).map((comment) => comment.line), [1, 2, 3, 4, 5, 6, 7, 8]);
    assert.equal(commentLines(source)[1].text, '// trailing', 'the code before a trailing comment is no comment');
});

test('a trailing comment opens at the first // outside a string literal', () => {
    const cases = [
        ['x(); // note', '// note'],
        ['Get("https://example.com/a");', null],
        ['Get("https://example.com/a"); // note', '// note'],
        ['Say("a \\" // b"); // note', '// note'],
        ['var p = @"C:\\"; // note', '// note'],
        ['var p = @"a "" // b";', null],
        ['var r = """a "//" b"""; // note', '// note'],
        ["var c = '\"'; // note", '// note'],
        ["get('http://a//b'); // note", '// note'],
        ['get(`//${host}/a`); // note', '// note'],
        ["const q = /[\"'`]/; // note", '// note'],
        ['f(/* a // b */ 1);', null],
        ['<p>See https://example.com, don\'t wait</p>', null],
        ['<br /> @* https://example.com *@', null]
    ];
    for (const [text, comment] of cases) {
        const { at } = trailingComment(text);
        assert.equal(at === -1 ? null : text.slice(at), comment, text);
    }
});

test('a // inside a string that spans lines is no trailing comment, and the one after it is', () => {
    const csharp = ['var a = """', '  x(); // inside', '  """; // after raw', 'var b = @"', 'y(); // inside', '"; // after verbatim'].join('\n');
    assert.deepEqual(commentLines(csharp).map((comment) => comment.text), ['// after raw', '// after verbatim']);
    const script = ['const a = `', 'x(); // inside', '`; // after'].join('\n');
    assert.deepEqual(commentLines(script).map((comment) => comment.text), ['// after']);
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
