import {createCanvas,loadImage} from "@napi-rs/canvas";
import assert from "node:assert/strict";
const src=createCanvas(1300,950), b64=src.toBuffer("image/png").toString("base64")
let listener,ocr="",ask,seq=0
globalThis.document={createElement:()=>createCanvas(1,1)}
globalThis.createImageBitmap=async blob=>{const obj=await loadImage(Buffer.from(await blob.arrayBuffer()));obj.close=()=>{};return obj}
globalThis.window={dispatchEvent(evt){ask=evt.detail},chrome:{webview:{
addEventListener(_,cb){listener=cb},
postMessage(json) {
 const {id,method,params}=JSON.parse(json)
 const result=method==="docReadChunk"?{base64:b64,eof:true}:
  method==="ocrAsset"?{text:ocr,ok:true}:
  method==="saveDataUrl"?{rel:"assets/"+(++seq)+".png",ok:true}:
  method==="readAssetBase64"?{ok:true,dataUrl:"data:image/png;base64,"+b64}:null
 assert.ok(result,method)
 listener({data:{id,result}})
}}}}
const {parseDocument}=await import("./src/lib/docParser.js")
const {askAboutQuestion,savePhoto}=await import("./src/lib/photo.js")
for(const [ext,inText,expected] of [[".jpg","求 1+1 的结果？",1],[".png","1. 选出下列各项正确的一项。\nA. 选项甲\nB. 选项乙\n2. 计算下列公式的值。",2],[".WEBP","",1],[".bmp","计算 3+2",1],[".jpeg","What is a photon?",1]]) {
 ocr=inText
 const result=await parseDocument({id:ext,ext,size:b64.length})
 console.log(ext,result.stats,result.blocks.map(x=>[x.text,x.imageRel]))
 assert.equal(result.kind,"image");assert.equal(result.stats.questions,expected)
 assert.ok(result.blocks.every(x=>x.imageRel===result.pages[0].ocrRel))
 assert.equal(result.stats.ocrPages,Number(Boolean(inText)))
}
const rel=await savePhoto(new File([Buffer.from(b64,"base64")],"photo.png",{type:"image/png"}))
await askAboutQuestion("question",rel,"题目编辑")
assert.ok(ask?.image?.startsWith("data:image/png"));assert.equal(ask.text,"question")
await assert.rejects(()=>parseDocument({id:"large",size:1e8,ext:".jpg"}),/64 MB/)
await assert.rejects(()=>parseDocument({id:"abort",ext:".jpg"},{control:{cancelled:()=>true}}),/停止/)
console.log("OK")

