const sharp=require("sharp"),fs=require("fs")
const svg=fs.readFileSync('src/icon.svg','utf8')
;(async()=>{
let sizes=[16,20,24,32,40,48,64,128,256],head=Buffer.alloc(6+16*sizes.length),parts=[head],pos=head.length
head.writeUInt16LE(1,2);head.writeUInt16LE(sizes.length,4)
for(let [i,n] of sizes.entries()){
const frame=n<=24?svg.replaceAll('stroke-width="16"','stroke-width="17"'):svg
let b=await sharp(Buffer.from(frame),{density:144}).resize(n,n).png().toBuffer()
let j=6+i*16;head[j]=head[j+1]=n%256;head.writeUInt16LE(1,j+4);head.writeUInt16LE(32,j+6);head.writeUInt32LE(b.length,j+8);head.writeUInt32LE(pos,j+12);pos+=b.length;parts.push(b)
}
fs.writeFileSync('src/icon.ico',Buffer.concat(parts))
})()
