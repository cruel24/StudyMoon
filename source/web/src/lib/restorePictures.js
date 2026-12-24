// Match only a broken placeholder. A removed image (empty list) stays removed.

// 资产文件名（宿主 App.cs 保存逻辑）：
//   img_/asset_/snip_ + yyyyMMdd_HHmmss_fff + _<10 位 hex guid> + 扩展名
// 旧版遗留命名没有 guid 段：img_yyyyMMdd_HHmmss_mmm.jpg（可选 guid 段兼容）。
// 返回时间戳分组 yyyyMMdd_HHmmss；不匹配返回 null。
const ASSET_RE = /^assets\/(?:img|asset|snip)_(\d{8}_\d{6})_\d{3}(?:_[0-9a-f]{6,12})?\.(png|jpe?g|webp|bmp|gif)$/i

export function matchAssetStamp(rel) {
  const m = ASSET_RE.exec(rel || '')
  return m ? m[1] : null
}

export function recoverPictures(notes, docs, files) {
  const byDate=new Map(), candidates={}, used=new Map()
  for(const f of files){
    const stamp = matchAssetStamp(f.rel)
    if(stamp) byDate.set(stamp, byDate.has(stamp) ? null : f.rel)
  }
  let restored=0
  function question(node){
    if(node?.attrs?.kind==='question' && Array.isArray(node.attrs.images))return node
    for(const child of node?.content||[]){const found=question(child);if(found)return found}
  }
  for(const n of notes){
    if(!n.sourceDocId||!n.sourceBlockId||n.combinedDoc||n.deletedAt)continue
    const q=question(n.doc)
    if(!q||q.attrs.images.length!==1||!q.attrs.images[0]||q.attrs.images[0].rel || typeof q.attrs.images[0]!=='object')continue
    const doc=docs.find(d=>d.id===n.sourceDocId)
    const block=doc?.blocks?.find(b=>b.id===n.sourceBlockId)
    if(block?.imageRel && files.some(f=>f.rel===block.imageRel)){
      q.attrs.images=[{rel:block.imageRel,caption:'原题截图'}];restored++;continue
    }
    const stamp=String(n.createdAt||'').slice(0,19).replace(/[T ]/,'_').replace(/[-:]/g,'')
    const match=byDate.get(stamp)
    if(!match)continue
    if(used.has(match)){delete candidates[used.get(match)];continue}
    used.set(match,n.id);candidates[n.id]=match
  }
  return {restored,candidates}
}
