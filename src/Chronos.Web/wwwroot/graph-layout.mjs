const CURVE_SPACING = 64;

/**
 * Projects model routes to Cytoscape elements without losing route identity.
 * Node and route IDs are separate model namespaces, while Cytoscape requires
 * one shared element-ID namespace, so renderer IDs are explicitly prefixed.
 */
export function projectEdges(edges, highlightedRouteIds = []) {
 const highlighted = new Set(highlightedRouteIds.map(String));
 const groups = new Map();

 for (const edge of edges) {
  const source = Number(edge.source);
  const target = Number(edge.target);
  const low = Math.min(source, target);
  const high = Math.max(source, target);
  const key = `${low}:${high}`;
  if (!groups.has(key)) groups.set(key, []);
  groups.get(key).push(edge);
 }

 const lanes = new Map();
 for (const group of groups.values()) {
  group.sort((a, b) => Number(a.id) - Number(b.id));
  group.forEach((edge, index) => {
   // Include reverse-direction routes in one unordered endpoint group. Convert
   // the canonical low→high lane to the route's own source→target orientation.
   const canonicalLane = index - (group.length - 1) / 2;
   const direction = Number(edge.source) <= Number(edge.target) ? 1 : -1;
   lanes.set(String(edge.id), {
    distance: canonicalLane * direction * CURVE_SPACING,
    labelOffsetY: Math.max(-30, Math.min(30, -canonicalLane * 60))
   });
  });
 }

 return edges.map(edge => {
  const routeId = String(edge.id);
  const classes = [edge.available ? 'active' : 'blocked'];
  if (highlighted.has(routeId)) classes.push('highlight');
  const lane = lanes.get(routeId) ?? { distance: 0, labelOffsetY: 0 };
  return {
   data: {
    ...edge,
    id: `route-${routeId}`,
    routeId,
    source: `node-${edge.source}`,
    target: `node-${edge.target}`,
    curveDistance: lane.distance,
    curveWeight: .5,
    labelOffsetY: lane.labelOffsetY,
    label: `${routeId} · ${edge.distance}`
   },
   classes: classes.join(' ')
  };
 });
}

/** Returns node element data with a renderer ID distinct from route IDs. */
export function projectNodes(nodes) {
 return nodes.map(node => ({
  data: { ...node, id: `node-${node.id}`, locationId: String(node.id) }
 }));
}
