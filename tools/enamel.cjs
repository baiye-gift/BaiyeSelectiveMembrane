// Original game sprites. Each SVG uses its own local registration box.
const {Resvg}=require('@resvg/resvg-js')
const fs=require('node:fs'), path=require('node:path')
const root=path.resolve(__dirname,'../art/source/enamel')
fs.mkdirSync(root,{recursive:true})
const ink='#322d3b', edge='#545264', white='#fff3cc', dark='#263c49'
const R=(x,y,w,h,r,c,s=0,k=ink)=>`<rect x="${x}" y="${y}" width="${w}" height="${h}" rx="${r}" fill="${c}" stroke="${k}" stroke-width="${s}"/>`
const P=(d,c='none',s=0,k=ink)=>`<path d="${d}" fill="${c}" stroke="${k}" stroke-width="${s}"/>`
const C=(x,y,r,c,s=0,k=ink)=>`<circle cx="${x}" cy="${y}" r="${r}" fill="${c}" stroke="${k}" stroke-width="${s}"/>`
const G=(transform,body)=>`<g transform="${transform}">${body}</g>`
function sprite(name,w,h,body){
 const svg=`<svg xmlns="http://www.w3.org/2000/svg" width="${w}" height="${h}" viewBox="0 0 ${w} ${h}" stroke-linejoin="round" stroke-linecap="round">
 <defs><linearGradient id="mesh" x2="0" y2="1"><stop stop-color="#24515f"/><stop offset=".45" stop-color="#48a6a3"/><stop offset="1" stop-color="#236671"/></linearGradient></defs>${body}</svg>`
 fs.writeFileSync(path.join(root,name+'.svg'),svg)
 fs.writeFileSync(path.join(root,name+'.png'),new Resvg(svg,{font:{loadSystemFonts:false}}).render().asPng())
}
function bolt(x,y){
 return C(x,y,10,ink)+C(x,y-1,7,'#dc8151')+C(x-1,y-3,5,'#ffce72')+P(`M${x-4} ${y+2}l7 -6`,'none',3,ink)
}
function frame(h){
 let body=R(4,4,248,h-8,24,'none',8)+R(20,20,216,h-40,19,'none',28,'#516073')+
 R(24,24,208,h-48,19,'none',16,'#80a3a2')+R(35,35,186,h-70,15,'none',9)+
 R(30,30,196,h-60,17,'none',3,'#cee2be')
 const corner=P('M6 46V23Q6 5 25 5H59L61 18L49 35L34 42L24 60H12Q5 60 6 46Z','#a38c83',6)+
 P('M9 42V22Q10 9 23 9H57L46 27L29 35L19 51H10Z','#ebd6ab')+
 P('M12 29V20Q12 12 26 12H47','none',5,white)+bolt(26,24)
 for(const x of [false,true]){
  let side=P(`M9 67V${h-67}`,'none',4,'#a2babe')
  let pad=R(5,h/2-33,30,66,7,'#845049',6)+R(8,h/2-29,23,51,5,'#ed9855')+
    P(`M12 ${h/2+11}v-32q0 -4 4 -4h9`,'none',4,'#ffdb86')
  for(let i=-1;i<=1;i++) pad+=P(`M14 ${h/2+i*11+1}l10 -5`,'none',4)
  body+=G(x?'translate(256 0) scale(-1 1)':'',corner+G(`translate(0 ${h}) scale(1 -1)`,corner)+side+pad)
 }
 for(let i=0;i<2;i++){
  let cap=R(67,4,122,27,7,'#968789',6)+R(70,7,116,16,4,'#e6d9bb')+
   P('M76 10H149M160 10h13','none',4,white)+P('M84 18h9M163 18h9','none',4,edge)
  body+=G(i?`translate(0 ${h}) scale(1 -1)`:'',cap)
 }
 if(h>256)for(const y of [118,394]){
  for(let x of [3,220]){
   body+=R(x,y-38,33,76,7,'#ae9583',6)+R(x+3,y-34,26,56,4,'#f3deb2')+bolt(x+16,y-14)+P(`M${x+9} ${y+9}h14`,'none',4,edge)
  }
 }
 return body
}
// Flat half-rails for faces shared by neighboring tiles.
sprite('rail',64,128,R(0,0,64,128,0,ink)+R(9,0,45,128,0,'#546878')+R(14,0,12,128,0,'#91b5aa'))
sprite('joint',64,64,R(0,0,64,64,0,ink)+R(9,9,46,46,7,'#586778')+P('M15 48V15H48','none',6,'#88afa5'))
sprite('tile',256,256,frame(256))
sprite('door',256,512,frame(512))
function mesh(name,h,opened){
 let m=R(0,0,256,h,15,'url(#mesh)')
 for(let j=0;j<h/32+1;j++)for(let i=0;i<8;i++){
   const x=8+i*36+(j%2)*18,y=j*32
   const hole=G(`translate(${x} ${y})`,P('M-11 -5L0 -11L11 -5V6L0 12L-11 6Z','#245469',3,'#297385')+
    P('M-10 7L0 13L10 7','none',3,'#8cd5ba')+P('M-9 -4L0 -9L9 -4','none',3,dark))
   if(!opened||x<48||x>208)m+=hole
 }
 if(opened) m+=R(45,0,166,h,14,'#67e2ce',0)+R(52,0,10,h,3,'#b6f8d9')+R(194,0,10,h,3,'#b6f8d9')
 m+='<g opacity=".19">'+P('M0 178L163 0H222L0 240Z M70 256L256 52V73L90 256Z','#fffdd8')+'</g>'
 sprite(name,256,h,opened?'<g opacity=".47">'+m+'</g>':m)
}
mesh('mesh',256,false);mesh('door-mesh',512,false);mesh('passage',512,true)
let bar=R(1,3,254,34,6,'#754945',6)+R(3,6,250,21,4,'#eda443')+P('M7 8H242','none',4,'#ffe5a0')
for(let x=22;x<214;x+=38)bar+=P(`M${x} 6h18l-12 21h-18Z`,ink)
bar+=R(204,1,50,38,6,'#a59383',5)+R(208,4,41,22,4,'#f4ddb4')+G('translate(-150 0) scale(1.66 1)',bolt(229,19))
sprite('left',256,40,bar);sprite('right',256,40,G('translate(256 0) scale(-1 1)',bar))
sprite('bus',64,64,R(4,7,56,50,12,'#785351',7)+R(7,11,50,31,7,'#e89750')+P('M12 16H51','none',5,white)+bolt(32,32))
sprite('lamp',64,32,R(2,2,60,28,12,dark,4)+R(8,7,48,17,7,'#f4ffef')+P('M13 19h37','none',4,'#9ad8c9'))
for(let line of [false,true])sprite(line?'outline':'arrow',40,32,P('M4 3L36 16L4 29L10 16Z',line?dark:'#ffdf7a',5,ink)+P('M6 5L33 16L6 27L12 16Z','none',3,line?'#e6ffed':'#fff0ac'))
