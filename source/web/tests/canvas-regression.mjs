import assert from 'node:assert/strict'
import { createCanvas, loadImage } from '@napi-rs/canvas'
import { shapeIsVisible, makePage, pageBounds, boundsOfItem, polygonSelect, translateItem, scaleItem, eraseItems, photoPaths, pageToPng, renderPageToCanvas, hitItem, ensureLayers } from '../src/lib/canvasEngine.js'

globalThis.document = { createElement: () => createCanvas(10,10) }
const pg = makePage({ w: 200, h: 100, infinite: true, bgType: 'blank' })
const el = { id:'e', type:'ellipse', cx:25, cy:50, rx:12, ry:18, color:'#00ff00' }
assert(shapeIsVisible(el, 1))
assert(!shapeIsVisible({...el, ry:0.1}, 1))
const ph = { id:'p', type:'photo', x:-60, y:20, w:40, h:30, rel:'assets/t.png' }
pg.items.push(ph,el)
ensureLayers(pg)
assert.equal(pageBounds(pg).x,-84)
assert.deepEqual(photoPaths(pg), [ph.rel])
assert(hitItem(ph,-30,21))
assert.deepEqual(polygonSelect(pg.items,[[-70,0],[0,0],[0,90],[-70,90]]),['p'])
assert.deepEqual(eraseItems([ph], -36,35,30,true),[ph])
assert.deepEqual(eraseItems([ph], -36,35,30,false),[ph])
const moved = translateItem({...ph}, 30, 20)
scaleItem(moved, -30,40,2,2)
assert.deepEqual(boundsOfItem(moved), {x:-30,y:40,w:80,h:60})
const red = createCanvas(10,10)
const rc = red.getContext('2d')
rc.fillStyle='red'
rc.fillRect(0,0,10,10)
const photos = new Map([[ph.rel,red]])
const url = pageToPng(JSON.parse(JSON.stringify(pg)),null,1600,photos)
const img = await loadImage(url)
assert.equal(img.width,426)
const output=createCanvas(img.width,img.height)
const ctx = output.getContext('2d')
ctx.drawImage(img,0,0)
assert.deepEqual([...ctx.getImageData(60,52,1,1).data],[255,0,0,255])
const preview=createCanvas(10,10)
renderPageToCanvas(preview,pg,{width:284,height:100,pixelRatio:1,photos})
assert.equal(preview.getContext('2d').getImageData(45,30,1,1).data[0],255)
pg.layers[0].visible=false
assert.equal(pageBounds(pg).x,0)
assert.deepEqual(photoPaths(pg),[])
const parts = eraseItems([{type:'stroke',points:[[0,0],[150,0]],layerId:'l'}],75,0,8,true)
assert.equal(parts.length,2)
assert(parts.every(i=>i.layerId==='l'))
console.log('Canvas regressions passed: shape commit, photo selection and transforms, erasing, layer visibility, infinite preview and PNG pixel checks')
