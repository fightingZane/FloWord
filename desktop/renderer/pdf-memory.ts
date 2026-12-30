// 保存动作仅由用户在阅读器中开启。只以文件内容摘要索引译文，不存 PDF、原文、文件路径或密钥。
export type SavedPage = {id:string; direction:string; block:string; text:string};
export type SavedDocument = {id:string; page:number; source:string; target:string};
const dbName = 'flowword-pdf-answers-v1';
export async function identifyPdf(bytes:ArrayBuffer) {
  const hash = await crypto.subtle.digest('SHA-256',bytes);
  return Array.from(new Uint8Array(hash), x=>x.toString(16).padStart(2,'0')).join('');
}

function database():Promise<IDBDatabase> {
  return new Promise((resolve,reject)=>{
    const request=indexedDB.open(dbName,1);
    request.onupgradeneeded=()=>{
      const db=request.result;
      db.createObjectStore('files',{keyPath:'id'});
      db.createObjectStore('answers',{keyPath:['id','direction','block']});
    };
    request.onsuccess=()=>resolve(request.result);
    request.onerror=()=>reject(request.error);
  });
}
const range=(id:string)=>IDBKeyRange.bound([id],[id,[]]);
async function rows<T>(mode:IDBTransactionMode,run:(files:IDBObjectStore,answers:IDBObjectStore)=>()=>T) {
  const db=await database();
  try {
    return await new Promise<T>((resolve,reject)=>{
      const tx=db.transaction(['files','answers'],mode);
      tx.onabort=()=>reject(tx.error);
      try {
        const read=run(tx.objectStore('files'),tx.objectStore('answers'));
        tx.oncomplete=()=>resolve(read());
      } catch(error) { tx.abort(); reject(error); }
    });
  } finally {db.close();}
}

export function loadPdf(id:string){
  return rows('readonly',(files,answers)=>{
    const file=files.get(id), saved=answers.getAll(range(id));
    return ()=>({file:file.result as SavedDocument|undefined, answers:saved.result as SavedPage[]});
  });
}

export function savePdfProgress(file:SavedDocument,records:SavedPage[],enable=false){
  return rows('readwrite',(files,answers)=>{
    const update=()=>{
      files.put(file);
      for(const row of records) if(row.id===file.id && row.text) answers.put(row);
    };
    if(enable) update();
    else {
      const existing=files.get(file.id);
      existing.onsuccess=()=>{ if(existing.result)update(); };
    }
    return ()=>undefined;
  });
}
export function forgetPdf(id?:string){
  return rows('readwrite',(files,answers)=>{
    if(id){files.delete(id);answers.delete(range(id));}
    else {files.clear();answers.clear();}
    return ()=>undefined;
  });
}
