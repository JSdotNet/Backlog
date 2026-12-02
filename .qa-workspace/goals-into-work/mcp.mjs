// QA helper: call one tool on the harness /mcp endpoint (streamable HTTP, JSON-RPC).
// Usage: node mcp.mjs <baseUrl> <tool|--list> [jsonArgs]
const [base, tool, argJson] = process.argv.slice(2);
const url = base.replace(/\/$/, '') + '/mcp';
let session;
async function rpc(method, params, id) {
  const headers = { 'content-type': 'application/json', accept: 'application/json, text/event-stream' };
  if (session) headers['mcp-session-id'] = session;
  const body = { jsonrpc: '2.0', method, params };
  if (id !== undefined) body.id = id;
  const res = await fetch(url, { method: 'POST', headers, body: JSON.stringify(body) });
  session = res.headers.get('mcp-session-id') ?? session;
  const text = await res.text();
  if (res.status >= 400) return { httpStatus: res.status, text };
  if (id === undefined) return null;
  const data = text.split('\n').filter(l => l.startsWith('data:')).map(l => l.slice(5)).join('') || text;
  return JSON.parse(data);
}
const init = await rpc('initialize', { protocolVersion: '2025-03-26', capabilities: {}, clientInfo: { name: 'qa', version: '1' } }, 1);
if (init?.httpStatus) { console.log(JSON.stringify(init)); process.exit(1); }
await rpc('notifications/initialized', {});
const out = tool === '--list'
  ? (await rpc('tools/list', {}, 2)).result.tools.map(t => t.name)
  : await rpc('tools/call', { name: tool, arguments: JSON.parse(argJson ?? '{}') }, 2);
console.log(JSON.stringify(out, null, 1));
