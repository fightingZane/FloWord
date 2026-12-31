"use strict";
// Start times belong to the supplied recordings. A word position is zero-based.
const lessons = [
 {id:"lake",name:"清晨的湖畔",heading:"The Glass Lake",art:"lake",length:16.34,lines:[
  [0,"The lake was crystal clear.","湖水清澈见底。",4,"清澈的，透明的","形容词","crystal clear","crystal 本义是水晶，在这里和 clear 连用，形容湖水清得能看见水底。也可以用它形容一件事说得明明白白。","/klɪr/"],
  [3.34,"We could see every stone beneath the water.","水下的每一块石头都看得一清二楚。",5,"在……下方","介词","beneath the water","beneath 说的是水面下方的位置。换成 under 也能表达这个意思。","/bɪˈniːθ/"],
  [6.62,"A breeze stirred the surface.","一阵微风吹皱了湖面。",2,"轻轻搅动","动词","stirred the surface","stir 的过去式。风让原本平静的水面有了波纹，这里的 surface 就是湖面。","/stɜːrd/"],
  [9.93,"The mountains began to dance.","群山开始起舞。",4,"摇曳，跳动","动词","began to dance","风吹皱湖面，山的倒影也跟着晃动。这里用 dance 让画面有了动感。","/dæns/"],
  [13.21,"For a moment, the whole world stood still.","有那么一刻，整个世界都静止了。",7,"静止的","形容词","stood still","stand still 表示静止不动。这里的 still 描写整个世界当时的状态。","/stɪl/"]
 ]},
 {id:"orchard",name:"把八月装进罐头",heading:"A Jar of August",art:"desk",length:20.88,lines:[
  [0,"I can can peaches.","我会把桃子做成罐头。",2,"把水果装罐保存","动词","can peaches","第二个 can 是动词原形，后面接宾语 peaches。点前一个 can，看看它在同一句话里为什么是另一种意思。","/kæn/"],
  [3.43,"My grandmother taught me how.","外婆教会了我怎么做。",2,"教会，传授","动词","taught me how","taught 是 teach 的过去式。how 后面省略了上句里提到的 to can peaches。","/tɔːt/"],
  [6.96,"We picked the fruit by hand.","我们亲手摘下果实。",1,"采摘","动词","picked the fruit","pick 有挑选、采摘等意思。宾语是果实，结合果园里的场景，这里说的是把果实从树上摘下来。","/pɪkt/"],
  [10.5,"We sealed the jars before sunset.","我们在日落前封好了罐子。",1,"把……密封","动词","sealed the jars","seal 在这里是动作。封紧罐子，才能把夏日的果香留住。作名词时，seal 还可以指海豹。","/siːld/"],
  [14.02,"The garden was bare by winter.","到了冬天，园子里已经光秃秃的。",3,"光秃秃的","形容词","was bare","bare 常表示没有覆盖物。这里指花园里的花木凋零，和前面丰收的情景形成对照。","/ber/"],
  [17.49,"One twist of the lid, and August was back.","一拧开罐盖，八月就回来了。",1,"旋转一下","名词","one twist of the lid","twist 是拧动的动作。打开罐子，桃子的香味让人想起了八月。","/twɪst/"]
 ]},
 {id:"ridge",name:"山脊上的第一缕光",heading:"First Light",art:"summit",length:19.96,lines:[
  [0,"We set off at dawn.","我们在黎明时出发。",1,"出发，动身","短语动词","set off","set 和 off 一起表示出发。at dawn 补充出发的时间。","/set/"],
  [3.27,"The trail wound through the pines.","小径蜿蜒穿过松林。",2,"蜿蜒前行","动词","wound through","这里是 wind 的过去式，读作 /waʊnd/。表示伤口的名词 wound 则读作 /wuːnd/。","/waʊnd/"],
  [6.58,"I carried a light pack.","我背着一个很轻的背包。",3,"轻的，重量小的","形容词","a light pack","light 修饰 pack，表示背包不重。听下一句里的 light，比较两种用法。","/laɪt/"],
  [9.89,"The first light reached the summit.","第一缕曙光照到了山顶。",2,"光线，曙光","名词","the first light","这里的 light 是主语的一部分，指清晨最早的光线。上一句它还是形容词。","/laɪt/"],
  [13.19,"We paused to catch our breath.","我们停下来喘口气。",3,"喘口气，缓一缓","习惯表达","catch our breath","爬山后停下来调整呼吸，用 catch our breath。这里的 to 引出停下来的目的。","/kætʃ/"],
  [16.48,"Every journey begins with a single step.","每段旅程都始于脚下的第一步。",1,"旅程，旅行","名词","every journey","主语 every journey 是单数，所以 begin 要用第三人称单数 begins。","/ˈdʒɝːni/"]
 ]}
];
const terms=s=>[...s.matchAll(/[A-Za-z]+(?:['’-][A-Za-z]+)*/g)].map(x=>x[0]);
const positionMeanings={
 "orchard.0.1":["能，会","情态动词","I can","第一个 can 表示能力，后面要接动词原形。这里紧跟的另一个 can 恰好就是那个动词。","/kən/"],
 "lake.0.3":["水晶般的，非常","强调用法","crystal clear","在 crystal clear 里，crystal 用来强调透明的程度。","/ˈkrɪstəl/"],
 "lake.0.1":["湖，湖泊","名词","the lake","用 the 指眼前这片特定的湖。","/leɪk/"],
 "orchard.0.3":["桃子","名词复数","can peaches","peach 的复数，在这里是第二个 can 的宾语。","/ˈpiːtʃɪz/"],
 "ridge.0.2":["出发，动身","短语动词","set off","off 是短语 set off 的一部分。整组一起理解就是出发。","/ɔːf/"],
 "ridge.0.4":["黎明，拂晓","名词","at dawn","at dawn 是时间状语。at dusk 表示在黄昏。","/dɔːn/"],
 "ridge.1.1":["小径，山路","名词","the trail","这里指穿过松林的步道。","/treɪl/"],
 "ridge.3.5":["山顶，顶峰","名词","reached the summit","这里指山的最高点。用在会议语境里还可以指峰会。","/ˈsʌmɪt/"]
};
const unit=(clip,n)=>lessons[clip].lines[n];
for(const l of lessons)l.lines.forEach((row,n)=>{
 if(!terms(row[1])[row[3]])throw Error(l.name+' '+n);
 positionMeanings[l.id+'.'+n+'.'+row[3]]=row.slice(4);
});
const sampleLookup={
 'journey':['旅程，旅行','名词','a long journey','journey 强调从一地到另一地的过程，也可以比喻一段学习或成长经历。','/ˈdʒɝːni/'],
 'light':['光；轻的','名词 / 形容词','first light / a light pack','用作名词时可以指光线，修饰背包时表示重量轻。','/laɪt/'],
 'clear':['清澈的；清楚的','形容词','crystal clear','描述水时强调清澈，描述思路或解释时强调清楚。','/klɪr/'],
 'can':['能，会；装罐','情态动词 / 动词','I can can peaches.','第一个 can 表示能力，第二个 can 表示装罐。','/kæn/'],
 'seal':['密封；海豹','动词 / 名词','seal the jar','seal 作动词时常表示封紧容器，作名词时也可以指海豹。','/siːl/']
};
