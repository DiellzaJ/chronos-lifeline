import { projectEdges, projectNodes } from './graph-layout.mjs';
let graphs = new WeakMap();
export function create(host, dotnet) {
 if (!window.cytoscape) throw new Error('Cytoscape.js failed to load.');
 const cy = window.cytoscape({container:host, elements:[], style:[
  {selector:'node',style:{'background-color':'#28d7bd','label':'data(label)','color':'#eaf2ff','font-size':10,'text-valign':'bottom','text-margin-y':7,'text-outline-width':2,'text-outline-color':'#0a1423','width':24,'height':24,'border-width':1,'border-color':'#a4f5e9'}},
  {selector:'node[kind = "Station"]',style:{'background-color':'#a78bfa','shape':'diamond'}},
  {selector:'edge',style:{'width':2,'line-color':'#577693','target-arrow-color':'#8dd8ff','target-arrow-shape':'triangle','curve-style':'unbundled-bezier','control-point-distances':'data(curveDistance)','control-point-weights':'data(curveWeight)','label':'data(label)','text-rotation':'autorotate','text-margin-y':'data(labelOffsetY)','font-size':8,'min-zoomed-font-size':6,'color':'#91a8c2','text-background-color':'#0b1524','text-background-opacity':.97,'text-background-padding':3,'z-index':1}},
  {selector:'edge.active',style:{'line-color':'#28d7bd','target-arrow-color':'#28d7bd','line-style':'solid','opacity':.9}},
  {selector:'edge.blocked',style:{'line-color':'#f07178','target-arrow-color':'#f07178','line-style':'dashed','opacity':.65}},
  {selector:'edge.highlight',style:{'line-color':'#8dd8ff','target-arrow-color':'#8dd8ff','width':5,'z-index':10}},
  {selector:'edge.blocked.highlight',style:{'line-color':'#f07178','target-arrow-color':'#f07178','line-style':'dashed','width':5,'opacity':.85,'z-index':10}},
  {selector:'node.connected',style:{'background-color':'#8dd8ff','border-color':'#d5f3ff','width':30,'height':30}},
  {selector:':selected',style:{'overlay-color':'#8dd8ff','overlay-opacity':.14,'overlay-padding':6}}
 ],layout:{name:'cose',animate:false,randomize:false,nodeRepulsion:5000,idealEdgeLength:100,gravity:.2},minZoom:.2,maxZoom:3});
 cy.on('tap','node',e=>{cy.nodes().removeClass('connected');e.target.closedNeighborhood('node').addClass('connected');dotnet.invokeMethodAsync('SelectLocation',Number(e.target.data('locationId')))});
 cy.on('tap','edge',e=>{cy.nodes().removeClass('connected');e.target.connectedNodes().addClass('connected');dotnet.invokeMethodAsync('SelectRoute',Number(e.target.data('routeId')))});
 graphs.set(host,{cy,dotnet});
}
export function update(host, nodes, edges, paths) {
 const state=graphs.get(host); if(!state)return; const cy=state.cy; const selected=cy.$(':selected').id();
 const projectedNodes=projectNodes(nodes); const projectedEdges=projectEdges(edges,paths);
 const count=Math.max(projectedNodes.length,1);cy.batch(()=>{cy.elements().remove();cy.add(projectedNodes.map((n,i)=>({data:n.data,position:{x:360+260*Math.cos(2*Math.PI*i/count),y:280+220*Math.sin(2*Math.PI*i/count)}})));cy.add(projectedEdges);});
 cy.layout({name:'cose',animate:false,randomize:false,nodeRepulsion:5000,idealEdgeLength:100,gravity:.2}).run();
 if(selected){const keep=cy.getElementById(selected);if(keep.length)keep.select();}
}
export function fit(host){const x=graphs.get(host);if(x)x.cy.fit(undefined,35)}
export function reset(host){const x=graphs.get(host);if(x){x.cy.reset();x.cy.fit(undefined,35)}}
export function labels(host,enabled){const x=graphs.get(host);if(x){const opacity=enabled?1:0;x.cy.nodes().style('text-opacity',opacity);x.cy.edges().style('text-opacity',opacity)}}
export function filter(host, query, showBlocked){const x=graphs.get(host);if(!x)return;const q=(query||'').toLowerCase();x.cy.nodes().forEach(n=>n.style('display',!q||n.data('label').toLowerCase().includes(q)?'element':'none'));x.cy.edges().forEach(e=>e.style('display',(!showBlocked&&!e.data('available'))||e.source().style('display')==='none'||e.target().style('display')==='none'?'none':'element'));}
export function dispose(host){const x=graphs.get(host);if(x){x.cy.destroy();graphs.delete(host)}}
