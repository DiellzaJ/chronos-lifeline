import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import { projectEdges, projectNodes } from '../src/Chronos.Web/wwwroot/graph-layout.mjs';

test('Galaxy Explorer binds the explicit filter choice and forwards derived visibility to GraphCanvas', () => {
 const source = readFileSync(new URL('../src/Chronos.Web/Components/Pages/Galaxy.razor', import.meta.url), 'utf8');

 assert.match(source, /<select @bind="RouteVisibilityChoice" aria-label="Route filter">/);
 assert.match(source, /<option value="all">Active and blocked<\/option>/);
 assert.match(source, /<option value="active">Active only<\/option>/);
 assert.match(source, /ShowBlocked => RouteVisibilitySelection\.ShowsBlocked\(RouteVisibilityChoice\)/);
 assert.match(source, /<GraphCanvas Scenario="Session\.Working" ShowBlocked="ShowBlocked"/);
 assert.doesNotMatch(source, /<option value="(?:true|false)">/);
});

const routeFixture = [
 { id: 1, source: 4, target: 2, distance: 2, available: true },
 { id: 5, source: 4, target: 2, distance: 3, available: true },
 { id: 11, source: 2, target: 3, distance: 3, available: true }
];

test('parallel routes have stable, distinct curves and independent exact-ID highlighting', () => {
 const projected = projectEdges(routeFixture, ['1', '11']);
 const byRoute = new Map(projected.map(edge => [edge.data.routeId, edge]));
 const route1 = byRoute.get('1');
 const route5 = byRoute.get('5');
 const route11 = byRoute.get('11');

 assert.notEqual(route1.data.curveDistance, route5.data.curveDistance);
 assert.notEqual(route1.data.labelOffsetY, route5.data.labelOffsetY);
 assert.equal(route1.data.label, '1 · 2');
 assert.equal(route5.data.label, '5 · 3');
 assert.equal(route1.data.source, 'node-4');
 assert.equal(route1.data.target, 'node-2');
 assert.match(route1.classes, /\bactive\b/);
 assert.match(route1.classes, /\bhighlight\b/);
 assert.match(route11.classes, /\bhighlight\b/);
 assert.doesNotMatch(route5.classes, /\bhighlight\b/);
 assert.match(route5.classes, /\bactive\b/);
 const reordered = projectEdges([...routeFixture].reverse(), ['1'])
  .filter(edge => edge.data.source === 'node-4' && edge.data.target === 'node-2')
  .map(edge => [edge.data.routeId, edge.data.curveDistance]).sort(([a], [b]) => Number(a) - Number(b));
 const original = projected.filter(edge => edge.data.source === 'node-4' && edge.data.target === 'node-2')
  .map(edge => [edge.data.routeId, edge.data.curveDistance]).sort(([a], [b]) => Number(a) - Number(b));
 assert.deepEqual(reordered, original);
});

test('reverse edges are placed on distinct physical lanes and blocked style survives highlighting', () => {
 const edges = projectEdges([
  { id: 8, source: 2, target: 4, distance: 2, available: false },
  { id: 1, source: 4, target: 2, distance: 2, available: true },
  { id: 5, source: 4, target: 2, distance: 3, available: true }
 ], ['8']);
 const canonicalLanes = edges.map(edge => edge.data.curveDistance *
  (Number(edge.data.source.slice(5)) <= Number(edge.data.target.slice(5)) ? 1 : -1));

 assert.equal(new Set(canonicalLanes).size, 3);
 assert.match(edges[0].classes, /\bblocked\b/);
 assert.match(edges[0].classes, /\bhighlight\b/);
});

test('renderer element IDs cannot collide across the location and route namespaces', () => {
 const node = projectNodes([{ id: 1, label: 'Sol' }])[0];
 const edge = projectEdges([{ id: 1, source: 1, target: 2, distance: 1, available: true }])[0];
 assert.equal(node.data.id, 'node-1');
 assert.equal(edge.data.id, 'route-1');
});
