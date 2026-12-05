"""Writes the declarations that testdata/chrome/computed-forms-156.tsv was recorded from.

Outputs next to the script's working directory:
  probe.txt          one case per line, `declarations|property,property,...`
  probe_chrome.html  a page that applies each case to a div and prints `declarations => property=value ; ...` into <pre id=o>

Open the page in Chrome for Testing 156.0.8078.47 (for example `chrome-headless-shell --dump-dom --virtual-time-budget=5000 file://.../probe_chrome.html`)
to record the values; the .tsv keeps the (declarations, property, value) rows this library reproduces. Python 3.13, standard library only.
"""
import json,sys
cases=[]
def c(css,props): cases.append(css+'|'+props)
sides=['top','right','bottom','left']
for sh in ['margin','padding','scroll-margin','scroll-padding']:
    ps=sh+','+','.join(sh+'-'+s for s in sides)
    pre='display:none;' if sh=='margin' else ''
    for v in ['10px','10px 20px','1px 2px 3px','1px 2px 3px 4px','1px 2px 1px 2px','1px 1px 3px 1px','1px 2px 3px 2px','0','1em','2.5em 1.123456789px','calc(1px + 2px)','calc(1px + 1em)','inherit','initial','unset','5%','5% 10%']:
        c(pre+sh+':'+v,ps)
    c(pre+sh+'-left:1px;'+sh+'-right:2px;'+sh+'-top:3px;'+sh+'-bottom:4px',ps)
    c(pre+sh+':1px;'+sh+'-left:2px',ps)
    c(sh+'-inline:1px 2px',sh+'-inline,'+sh+'-inline-start,'+sh+'-inline-end,'+sh+',left')
    c(sh+'-block:3px',sh+'-block,'+sh+'-block-start,'+sh+'-block-end')
    c(sh+'-inline:1px',sh+'-inline')
c('display:none;margin:auto','margin,margin-left')
c('display:none;margin:auto 1px','margin,margin-left,margin-top')
c('display:none;margin-inline:auto','margin-inline,margin-left')
# inset
for pos in ['absolute','static','relative']:
    for v in ['0','10px','10px 20px','1px 2px 3px','1px 2px 3px 4px','auto','auto 1px','5%','1em','calc(1px + 2px)','inherit']:
        c('display:none;position:'+pos+';inset:'+v,'inset,top,right,bottom,left')
c('display:none;inset-inline:1px 2px','inset-inline,inset-inline-start,left,right')
c('display:none;inset-block:3px','inset-block,top,bottom')
c('display:none;top:1px;right:2px','inset')
c('display:none;position:absolute;top:1px;right:2px;bottom:1px;left:2px','inset')
# outline
for v in ['1px solid red','red','none','2px dotted','thick double blue','auto','medium','5px','solid','invert','1px solid currentcolor','1px solid #123456','1px solid rgb(1 2 3 / .5)','0 solid red','2px solid transparent','inherit','initial','10px dashed','1px solid red;outline-offset:3px','outline-style:none;outline-width:5px','1px solid;outline-color:green','solid;outline-width:thin']:
    css=v if v.startswith('outline-') else 'outline:'+v
    c(css,'outline,outline-width,outline-style,outline-color,outline-offset')
c('outline:2px solid;outline-offset:2px;color:red','outline,outline-color')
c('display:none;outline:2px solid;color:red','outline,outline-color')
c('outline:1.5px solid red','outline,outline-width')
c('outline:2.9px solid red','outline,outline-width')
c('outline:0.4px solid red','outline,outline-width')
# animation
ap='animation,animation-name,animation-duration,animation-timing-function,animation-delay,animation-iteration-count,animation-direction,animation-fill-mode,animation-play-state,animation-timeline,animation-composition,animation-range-start,animation-range-end'
for v in ['foo 1s','foo','none','1s','foo 1s ease-in 2s infinite alternate both paused','foo 1s, bar 2s','foo 1s ease, bar 2s linear 1s','foo 1s steps(4, jump-end)','foo 1s cubic-bezier(0.1, 0.7, 1, 0.1)','foo 100ms','foo 1.5s 500ms','foo 1s infinite','foo 2','foo 1s 3','foo 1s reverse','foo 1s alternate-reverse','foo 1s forwards','foo 1s backwards','foo 1s linear(0, 1)','initial','inherit','unset','foo 1s step-start','foo 1s step-end','foo 0s','foo auto','foo 1s -1s','foo 1.23456789s','foo 1s 0.123456789','foo 1s steps(4,start)','foo 1s ease-in-out','foo 1s ease-in, none','foo 1s,bar 1s,baz 2s','foo 1s infinite;animation-name:a,b,c','foo 1s;animation-delay:1s,2s','foo 1s;animation-duration:1s,2s','foo 1s;animation-timeline:scroll()','foo 1s;animation-composition:add','foo 1s;animation-range-start:10%']:
    c('animation:'+v,ap)
c('animation-name:a,b;animation-duration:1s','animation,animation-name,animation-duration')
tp='transition,transition-property,transition-duration,transition-timing-function,transition-delay,transition-behavior'
for v in ['opacity 1s','all 1s','none','1s','opacity 1s ease-in 2s','opacity 1s, color 2s','opacity 1s, color 2s linear 1s','opacity 1s allow-discrete','all 0s','initial','inherit','unset','opacity 100ms','opacity 1.5s 500ms','width 1s steps(4, jump-end)','opacity 1s cubic-bezier(0.1, 0.7, 1, 0.1)','opacity 1s ease-in-out','opacity 1s step-start','opacity 1.23456789s','opacity 1s,color 1s,width 2s','opacity,color 1s','opacity 1s linear(0, 1)','opacity 1s;transition-duration:1s,2s','opacity 1s;transition-delay:1s,2s','transition-property:opacity,color;transition-duration:1s','opacity 1s -1s','opacity 1s normal']:
    c('transition:'+v if not v.startswith('transition-') else v,tp)
c('transition-property:opacity,color;transition-duration:1s','transition,transition-property')
# other shorthands
c('overflow:hidden','overflow,overflow-x,overflow-y')
c('overflow:hidden scroll','overflow,overflow-x,overflow-y')
c('overflow:clip visible','overflow,overflow-x,overflow-y')
c('overflow-x:hidden','overflow,overflow-x,overflow-y')
c('overflow:auto;overflow-x:visible','overflow,overflow-x,overflow-y')
c('overflow:hidden hidden','overflow')
c('overflow:visible','overflow')
for v in ['1px','1px 2px','10px 1.5em','normal','normal 5px','calc(1px + 2px)','5%','1px 1px']:
    c('gap:'+v,'gap,row-gap,column-gap,grid-gap,grid-row-gap')
c('row-gap:2px','gap')
for v in ['1','2 3','1 1 0%','none','auto','0 0 auto','1 2 10px','10px','1 1','initial','0 1 auto','1 0','1 1 0px','2 2 50%','1.5 1.23456789 10px','inherit']:
    c('flex:'+v,'flex,flex-grow,flex-shrink,flex-basis')
for v in ['row','column wrap','wrap','row nowrap','column-reverse wrap-reverse','row wrap','nowrap','initial']:
    c('flex-flow:'+v,'flex-flow,flex-direction,flex-wrap')
for v in ['none','disc','square inside','url(a.png) outside','decimal','inside','url(a.png)','inside none','circle outside none','initial','"x" inside','symbols(cyclic "a")']:
    c('list-style:'+v,'list-style,list-style-type,list-style-position,list-style-image')
for v in ['2','100px','3 100px','auto','2 auto','auto auto','10em 3','initial']:
    c('columns:'+v,'columns,column-count,column-width')
for v in ['1px solid red','solid','red','thick','2px dotted blue','none','initial','medium none currentcolor','1px solid']:
    c('column-rule:'+v,'column-rule,column-rule-width,column-rule-style,column-rule-color')
for v in ['underline','none','underline red','underline dotted red','line-through underline','underline wavy','underline 2px','overline solid green 3px','underline from-font','red','initial','underline spelling-error','underline blue 5%']:
    c('text-decoration:'+v,'text-decoration,text-decoration-line,text-decoration-style,text-decoration-color,text-decoration-thickness')
for v in ['none','filled red','circle','open dot','sesame blue','"x"','filled','red']:
    c('text-emphasis:'+v,'text-emphasis,text-emphasis-style,text-emphasis-color')
for v in ['center','start end','space-between','normal','stretch start','center center','baseline','first baseline','last baseline','safe center','unsafe end','space-around space-evenly','left','normal normal','initial']:
    c('place-content:'+v,'place-content,align-content,justify-content')
for v in ['center','start end','normal','stretch','baseline','center normal','last baseline','safe center','legacy','self-start left','auto','initial']:
    c('place-items:'+v,'place-items,align-items,justify-items')
for v in ['center','start end','auto','stretch','baseline','normal','safe end','last baseline','initial']:
    c('place-self:'+v,'place-self,align-self,justify-self')
# font
for v in ['12px serif','bold 12px/1.5 Arial','italic small-caps bold 12px/20px "Helvetica Neue", sans-serif','1em serif','menu','small-caps 12px serif','12px/normal serif','condensed 12px serif','oblique 10deg 12px serif','12.123456789px serif','larger serif','200 12px serif','ultra-condensed 12px serif','italic 12px serif','12px/1.123456789 serif','12px/10px serif','12px/150% serif','initial','inherit','bold 12px serif;font-variant-caps:small-caps','12px serif;font-variant-ligatures:none','12px serif;font-kerning:none','12px serif;font-stretch:120%','12px serif;font-size-adjust:0.5','12px serif;font-feature-settings:"liga" 0','12px serif;font-variation-settings:"wght" 400','12px serif;font-optical-sizing:none']:
    c('font:'+v if not v.startswith(('bold 12px serif;font','12px serif;font')) else 'font:'+v,'font,font-style,font-variant,font-weight,font-stretch,font-size,line-height,font-family,font-size-adjust,font-kerning,font-variant-caps')
for v in ['normal','none','small-caps','common-ligatures','all-small-caps','oldstyle-nums','ruby','sub','historical-forms','common-ligatures small-caps','initial']:
    c('font-variant:'+v,'font-variant,font-variant-caps,font-variant-ligatures,font-variant-numeric,font-variant-alternates,font-variant-east-asian,font-variant-position,font-variant-emoji')
# background
for v in ['red','url(a.png)','url(a.png) no-repeat','url(a.png) center / cover','red url(a.png) repeat-x fixed','none','transparent','linear-gradient(red, blue)','url(a.png) 10px 20px','url(a.png) left top / 50% auto','url(a.png), url(b.png)','url(a.png) padding-box content-box','url(a.png) border-box','url(a.png) 0 0 / 10px 10px no-repeat red','initial','inherit','url(a.png) center','url(a.png) top','url(a.png) right 10px top 5px','url(a.png) repeat-y','url(a.png) round space','url(a.png) scroll local','#12345678','rgb(1 2 3 / .5) url(a.png)']:
    c('background:'+v,'background,background-color,background-image,background-position,background-size,background-repeat,background-attachment,background-origin,background-clip,background-position-x,background-position-y')
for v in ['center','left top','10px 20px','right 10px top 5px','0 0','50% 50%','left','top','bottom right','center bottom','10%','left 10px','calc(1px + 2%) 5px','center 10px','left 1.23456789px','center, left top']:
    c('background-position:'+v,'background-position,background-position-x,background-position-y')
for v in ['center','left top','10px 20px','50% 50%','bottom right 10px']:
    c('object-position:'+v,'object-position')
    c('perspective-origin:'+v,'perspective-origin')
    c('transform-origin:'+v,'transform-origin')
# grid
for v in ['a','1','1 / 3','a / b','span 2','1 / span 2','auto','span 2 / 3','1 / 2 / 3 / 4','a / b / c','a / 1 / b / 2','auto / auto','1 / auto','a a','-1 / 1']:
    c('grid-area:'+v,'grid-area,grid-row,grid-column,grid-row-start,grid-row-end,grid-column-start,grid-column-end')
for v in ['1','1 / 3','a / a','span 2','auto','auto / auto','1 / auto','a / b','a / span 2']:
    c('grid-row:'+v,'grid-row,grid-row-start,grid-row-end')
for v in ['none','auto-flow','"a b" "c d"','auto-flow / 1fr','100px / 200px','repeat(2, 1fr) / auto','[a] 1fr / [b] 2fr','"a" 100px / 1fr','row dense','column','auto-flow dense 100px / 1fr','1fr / auto-flow','1fr / auto-flow dense 20px']:
    c('grid:'+v,'grid,grid-template,grid-template-rows,grid-template-columns,grid-template-areas,grid-auto-flow,grid-auto-rows,grid-auto-columns')
for v in ['none','100px 200px / auto','"a b" "c d"','"a" 1fr / auto','repeat(2, 1fr) / 100px','[x] "a" [y] / [z] 1fr','subgrid','1fr / subgrid','"a a" 10px "b b" 20px / 1fr 2fr','repeat(auto-fill, 100px) / none']:
    c('grid-template:'+v,'grid-template,grid-template-rows,grid-template-columns,grid-template-areas')
for v in ['auto','10px','10px 20px','auto 10px','none','none auto','1px 2px']:
    c('contain-intrinsic-size:'+v,'contain-intrinsic-size,contain-intrinsic-width,contain-intrinsic-height')
for v in ['auto 10px','auto none']:
    c('contain-intrinsic-size:'+v,'contain-intrinsic-size')
for v in ['1px','1px 2px','0','1.123456789px 2px','calc(1px + 1px)','1em','inherit','initial']:
    c('border-spacing:'+v,'border-spacing')
for v in ['auto','contain','none auto','contain none','auto contain','initial','contain contain']:
    c('overscroll-behavior:'+v,'overscroll-behavior,overscroll-behavior-x,overscroll-behavior-y')
for v in ['none','x','y both','x mandatory','block proximity','inline','both']:
    c('scroll-snap-type:'+v,'scroll-snap-type')
for v in ['none','url(a.png) center / cover','linear-gradient(red, blue)','url(a.png) no-repeat','url(a.png) exclude','url(a.png) content-box','url(a.png) 10px 20px / 5px','url(a.png) luminance','url(a.png) padding-box border-box','initial']:
    c('mask:'+v,'mask,mask-image,mask-position,mask-size,mask-repeat,mask-origin,mask-clip,mask-composite,mask-mode')
for v in ['none','auto','path("M0 0 L 10 10")','10px 20px','10px 20px auto 45deg','left top / 5px 5px','right 30deg','none 10px','ray(45deg closest-side)','path("M 0 0") 10px / 20px 5px 30deg','initial']:
    c('offset:'+v,'offset,offset-position,offset-path,offset-distance,offset-rotate,offset-anchor')
for v in ['normal','nowrap','balance','pretty','wrap','stable','nowrap balance','wrap pretty','initial']:
    c('text-wrap:'+v,'text-wrap,text-wrap-mode,text-wrap-style')
for v in ['normal','pre','nowrap','pre-wrap','pre-line','break-spaces','collapse nowrap','preserve nowrap','preserve-breaks wrap','preserve-spaces','initial']:
    c('white-space:'+v,'white-space,white-space-collapse,text-wrap-mode')
for v in ['size','inline-size','sidebar / inline-size','a b / size','none','sidebar','a','normal / size','initial']:
    c('container:'+v,'container,container-name,container-type')
for v in ['none','auto','2px 3px','auto 1px','1px auto','10px 20px auto','trim-both','trim-start auto','text-top text-bottom','cap alphabetic','initial','1 2','1 text-bottom']:
    c('text-box:'+v,'text-box,text-box-trim,text-box-edge')
for v in ['auto','10%','50% 20%','none','3','inherit','2','10px']:
    c('scroll-timeline:'+v,'scroll-timeline')
for v in ['1px 2px','none','1px','1px 2px 3px red','inset 1px 2px','1px 2px, 3px 4px blue','1px 2px 3px 4px','red 1px 2px','1.123456789px 2px','1px 2px 3px rgba(0,0,0,.123456789)','currentcolor 1px 2px','1px 2px 0 0 #123']:
    c('box-shadow:'+v,'box-shadow')
    c('text-shadow:'+v if not v.startswith('inset') and len(v.split(' '))<5 else 'text-shadow:none','text-shadow')
for v in ['url(a.png) 10 round','url(a.png) 10 / 5px / 2px repeat','none','linear-gradient(red,blue) 1','url(a.png) 10% 20% fill / 1 2 / 3px 4px round space','url(a.png)','initial']:
    c('border-image:'+v,'border-image,border-image-source,border-image-slice,border-image-width,border-image-outset,border-image-repeat')
for v in ['1px','1px 2px','1px 2px 3px','1px 2px 3px 4px','1px / 2px','1px 2px / 3px','10%','1px 1px 1px 1px / 2px 2px 2px 2px','1px 2px / 3px 4px','1.123456789px','5px / 5px','50%','1em','calc(1px + 2px)','1px 2px 3px 4px / 4px 3px 2px 1px']:
    c('border-radius:'+v,'border-radius,border-top-left-radius,border-top-right-radius,border-bottom-right-radius,border-bottom-left-radius')
for v in ['1px','1px 2px','1px 2px 3px 4px','1px 2px 3px','10px 20px','1px 1px 1px 1px','auto','1.123456789px']:
    c('border-width:'+v,'border-width,border-top-width,border-right-width,border-bottom-width,border-left-width')
for v in ['1px solid red','1px','solid','red','none','thin dotted','medium solid blue','0 none','2px solid rgb(1 2 3 / .5)','1px solid;border-left:2px dashed blue','inherit','initial','5.5px solid','1px solid currentcolor','1.5px solid red','0.5px solid red']:
    c('border:'+v,'border,border-width,border-style,border-color,border-top,border-left,border-top-width,border-top-style,border-top-color,border-block,border-inline')
for v in ['1px solid red','1px','solid','none','2px dotted blue','initial']:
    c('border-block:'+v,'border-block,border-block-start,border-block-end,border-block-width,border-block-style,border-block-color')
    c('border-inline:'+v,'border-inline,border-inline-start,border-inline-end,border-inline-width,border-inline-style,border-inline-color')
for v in ['10px','10px 20px','1px 2px 3px 4px','auto','10%']:
    c('inset:'+v+';position:absolute','inset')
c('display:none;margin-block:1px 2px','margin-block')
c('display:none;padding-block:1px 2px','padding-block')
c('display:none;padding-inline:1px 2px','padding-inline')
for v in ['1px 2px','10px','auto','10px auto','100px 200px']:
    c('display:none;min-block-size:1px;inline-size:'+v.split(' ')[0],'inline-size,block-size,min-block-size')
for v in ['16 / 9','1','auto','auto 16 / 9','4/3','1.5','2 / 1.5','auto 1','calc(16)/9']:
    c('aspect-ratio:'+v,'aspect-ratio')
for v in ['none','auto','auto none','1s','1s 2s','2s 1s']:
    c('view-transition-name:'+v,'view-transition-name')
for v in ['all','none','opacity, color','inherit']:
    c('will-change:'+v,'will-change')
for v in ['none','scale(1.123456789)','translate(1.123456789px, 2px)','rotate(45deg)','translateX(1px) rotate(0.5turn)','matrix(1,0,0,1,1.123456789,2)','scale(1.5) translate(10px)']:
    c('transform:'+v,'transform')
for v in ['none','10px','10px 20px','1.123456789px 2px 3px','50%']:
    c('translate:'+v,'translate')
for v in ['none','1.5','1.5 2','1.123456789 2 3','50%']:
    c('scale:'+v,'scale')
for v in ['none','45deg','x 45deg','1 2 3 45deg','0.5turn','1.123456789rad','100grad','z 90deg']:
    c('rotate:'+v,'rotate')
# precision
for v in ['1.23456789px','100.123456px','1234567.891px','0.0000012345px','0.1px','0.5px','1pt','1pc','1in','1cm','1mm','1q','0.1em','1.5em','calc(1px/3)','12.3456789pt','99999.99999px','0.123456789px','100000.5px','10000.55px','1e3px','1.5e-3px','0.0005px','-0.5px','1.000001px','123456.7px','12345.67px']:
    c('font-size:'+v+';letter-spacing:'+v+';word-spacing:'+v+';text-indent:'+v+';outline-offset:'+v+';text-underline-offset:'+v,'font-size,letter-spacing,word-spacing,text-indent,outline-offset,text-underline-offset')
for v in ['1.23456789','0.5','2','.123456789','1.0','100.5','0.0000001','12345.6789','1e2','-0','calc(1/3)','calc(2/3)']:
    c('opacity:'+v+';line-height:'+v+';flex-grow:'+v+';order:1;font-weight:'+v+';zoom:'+v+';tab-size:'+v,'opacity,line-height,flex-grow,font-weight,zoom,tab-size')
for v in ['1.23456789%','33.333333%','calc(100%/3)','0.00001%','100.123456%','1e2%']:
    c('display:none;width:'+v+';margin-left:'+v+';font-size:'+v+';line-height:'+v+';padding-top:'+v+';border-top-left-radius:'+v+';text-indent:'+v,'width,margin-left,font-size,line-height,padding-top,border-top-left-radius,text-indent')
for v in ['45.123456789deg','1turn','0.5turn','100grad','3.14159265rad','-45deg','720deg','calc(1turn/3)']:
    c('rotate:'+v+';hue-rotate:1','rotate')
    c('filter:hue-rotate('+v+')','filter')
    c('transform:rotate('+v+')','transform')
for v in ['1.23456789s','100ms','0.0001s','1.5ms','1234.5678ms','calc(1s/3)','-0.5s']:
    c('transition-duration:'+v+';transition-delay:'+v+';animation-duration:'+v+';animation-delay:'+v,'transition-duration,transition-delay,animation-duration,animation-delay')
# colors
cols=['red','#f00','#ff0000','#f008','#ff000080','#12345678','#abcdef','#ABCDEF','rgb(255 0 0)','rgb(255, 0, 0)','rgba(1,2,3,.5)','rgb(1 2 3 / 50%)','rgb(1.5 2.5 3.5)','rgb(1.4 2.4 3.4)','rgb(0.5 0.5 0.5)','rgb(255.5 -3 300)','rgb(10% 20% 30%)','rgb(33.3333% 50% 99.9%)','rgb(1 2 3 / .123456789)','rgb(1 2 3 / .5)','rgb(1 2 3 / .004)','rgb(1 2 3 / .002)','rgb(1 2 3 / .996)','rgb(1 2 3 / .999)','rgb(1 2 3 / 0)','rgb(1 2 3 / 1)','rgb(1 2 3 / 2)','rgb(1 2 3 / -1)','rgb(1 2 3 / .33)','rgb(1 2 3 / .333)','rgb(1 2 3 / .3333)','rgb(1 2 3 / .667)','rgb(1 2 3 / .1)','rgb(1 2 3 / .2)','rgb(1 2 3 / .7)','rgb(1 2 3 / .25)','rgb(1 2 3 / .75)','rgb(1 2 3 / 10%)','rgb(1 2 3 / 33%)','rgb(1 2 3 / 33.3%)','rgb(1 2 3 / 99%)','rgb(1 2 3 / 1%)','rgb(1 2 3 / 0.5%)','rgb(1 2 3 / 50.5%)','#00000001','#000000fe','#0000','#000f','rgb(none 2 3)','rgb(1 2 3 / none)','hsl(120 100% 50%)','hsl(120deg 100% 25% / .5)','hsl(0.5turn 50% 50%)','hsla(120, 100%, 50%, .3)','hsl(120.123456 33.3333% 66.6667%)','hsl(361 50% 50%)','hsl(-60 50% 50%)','hsl(120 150% 50%)','hwb(120 20% 30%)','hwb(120 20% 30% / .5)','hwb(0 0% 0%)','hwb(200 50% 50%)','hwb(200 60% 60%)','transparent','currentcolor','rebeccapurple','ButtonText','Canvas','Highlight','AccentColor','lab(50% 20 -30)','lab(50.123456% 20.123456 -30.123456)','lab(50% 20 -30 / .5)','lab(0% 0 0)','lab(100% 0 0)','lab(120% 0 0)','lab(50% 200 -300)','lch(50% 40 270)','lch(50% 40 270 / .5)','lch(50.123456% 40.123456 270.123456deg)','lch(0% 0 0)','oklab(50% 0.1 -0.1)','oklab(0.5 0.1 -0.1)','oklab(0.123456789 0.123456789 -0.123456789)','oklab(0.5 0.1 -0.1 / .5)','oklab(1 0 0)','oklab(0 0 0)','oklch(50% 0.1 270)','oklch(0.5 0.1 270 / .5)','oklch(0.123456789 0.123456789 270.123456789)','oklch(0.7 0.15 150)','oklch(70% 0.15 150deg)','oklch(0 0 0)','oklch(1 0 0)','oklch(0.5 0 none)','oklch(none none none)','color(srgb 1 0 0)','color(srgb 0.123456789 0.5 0.5)','color(srgb 1 0 0 / .5)','color(srgb 1.5 -0.5 0.5)','color(srgb 50% 50% 50%)','color(srgb-linear 0.5 0.5 0.5)','color(display-p3 1 0 0)','color(display-p3 0.123456789 0.5 0.5)','color(display-p3 1 0 0 / .5)','color(a98-rgb 1 0 0)','color(prophoto-rgb 1 0 0)','color(rec2020 1 0 0)','color(xyz 0.5 0.5 0.5)','color(xyz-d50 0.5 0.5 0.5)','color(xyz-d65 0.5 0.5 0.5)','color(xyz-d65 0.123456789 0.5 0.5)','color(srgb none 0 0)','color(display-p3 1 1 1)','color(display-p3 0 0 0)','color-mix(in srgb, red, blue)','color-mix(in srgb, red 30%, blue)','color-mix(in srgb, red, blue 70%)','color-mix(in oklab, red, blue)','color-mix(in lab, red, blue)','color-mix(in hsl, red, blue)','color-mix(in hsl longer hue, red, blue)','color-mix(in srgb, red 25%, blue 25%)','color-mix(in srgb, rgb(1 2 3 / .5), blue)','color-mix(in oklch, red, blue)','color-mix(in display-p3, red, blue)','color-mix(in xyz, red, blue)','color-mix(in srgb-linear, red, blue)','color-mix(in srgb, red 0%, blue)','color-mix(in srgb, transparent, blue)','color-mix(in srgb, red, transparent)','color-mix(in lch, red, blue)','color-mix(in hwb, red, blue)','color-mix(in srgb, white, black)','color-mix(in srgb, #123456, #abcdef 33%)','light-dark(red, blue)','color-mix(in srgb, red 33.33333%, blue)','rgb(from red r g b)','rgb(from red r g b / .5)','hsl(from red h s l)','oklch(from red l c h)','oklch(from red calc(l + 0.1) c h)','lab(from red l a b)','color(from red srgb r g b)','color(from red display-p3 r g b)','rgb(from red calc(r / 2) g b)','hwb(from red h w b)','lch(from red l c h)','oklab(from red l a b)','color(from red xyz x y z)','rgb(from #123456 r g b / alpha)','rgb(from rgb(1 2 3 / .5) r g b / alpha)','hsl(from rgb(1 2 3 / .5) h s l / alpha)','color-mix(in srgb, red, color-mix(in srgb, blue, green))','rgb(calc(1 + 2) 2 3)','rgb(calc(100 * 2.55) 0 0)','rgb(1 2 calc(3 / 2))','rgb(1 2 3 / calc(1 / 3))','hsl(calc(1turn / 3) 50% 50%)','rgb(1 2 3 / calc(50% + 10%))']
for v in cols:
    c('color:'+v,'color')
for v in ['red','rgb(1.5 2.5 3.5 / .123456)','color(display-p3 0.123456789 .5 .5)','oklch(0.5 0.1 270 / .5)','lab(50% 20 -30)','#12345678','color-mix(in srgb, red, blue)']:
    c('background-color:'+v+';border-top-color:'+v+';outline-color:'+v+';column-rule-color:'+v+';text-decoration-color:'+v+';caret-color:'+v+';accent-color:'+v+';fill:'+v+';stroke:'+v+';text-emphasis-color:'+v+';scrollbar-color:'+v+' '+v+';flood-color:'+v+';stop-color:'+v+';lighting-color:'+v,'background-color,border-top-color,outline-color,column-rule-color,text-decoration-color,caret-color,accent-color,fill,stroke,text-emphasis-color,scrollbar-color,flood-color,stop-color,lighting-color')
for v in ['linear-gradient(red, blue)','linear-gradient(to right, rgb(1 2 3 / .5), #123456)','linear-gradient(45.123456789deg, red 10.123456789%, blue 90px)','radial-gradient(circle at 10% 20%, red, blue)','conic-gradient(from 0.5turn, red, blue)','linear-gradient(in oklch, red, blue)','linear-gradient(0.25turn, red 0 50%, blue 0)','repeating-linear-gradient(red 0px, blue 10px)','image-set(url(a.png) 1x, url(b.png) 2x)','url(a.png)','url("a b.png")','linear-gradient(red calc(1px + 2px), blue)','linear-gradient(color-mix(in srgb, red, blue), blue)','linear-gradient(red, 50%, blue)']:
    c('background-image:'+v,'background-image')
for v in ['drop-shadow(1px 2px 3px red)','blur(1.123456789px)','brightness(1.5)','contrast(150%)','hue-rotate(45deg)','grayscale(0.5)','opacity(50%)','saturate(2) sepia(.3)','invert(1)','url(#a)','blur(0)','drop-shadow(1px 2px)','none']:
    c('filter:'+v,'filter')
    c('backdrop-filter:'+v,'backdrop-filter')
for v in ['inset(10px)','circle(50% at 10px 20px)','ellipse(1px 2px)','polygon(0 0, 10px 10px, 5px 5px)','inset(1px round 2px)','path("M0 0")','none','circle()','circle(closest-side)','inset(10% 20% 30% 40%)','polygon(evenodd, 0 0, 1px 1px)','circle(1.123456789px)','border-box','circle(50%) border-box']:
    c('clip-path:'+v,'clip-path')
    c('shape-outside:'+v,'shape-outside')
c('quotes:"a" "b"','quotes')
for v in ['0','1','1.5','1.123456789','-1']:
    c('stroke-width:'+v+'px;stroke-dashoffset:'+v+'px;stroke-miterlimit:'+v+';stroke-opacity:'+v+';fill-opacity:'+v+';flood-opacity:'+v+';stop-opacity:'+v+';shape-image-threshold:'+v+';font-size-adjust:'+v+';orphans:2;widows:3','stroke-width,stroke-dashoffset,stroke-miterlimit,stroke-opacity,fill-opacity,flood-opacity,stop-opacity,shape-image-threshold,font-size-adjust')

for v in ['0.5px','1.5px','2.7px','1.5px 2.5px','1.9px 0.1px','10.5px','1em','0']:
    c('border-spacing:'+v,'border-spacing')
for v in ['0','0.5px','-0.5px','2.7px','-2.7px','1em']:
    c('outline-offset:'+v,'outline-offset')
for v in ['transparent','rgba(0,0,0,0)','rgb(1 2 3/.5)','#abc','#ABCD','hsl(0 0% 50%)','rgb(255 255 255 / .5)','ButtonFace','color-mix(in srgb, red 50%, transparent)']:
    c('background-color:'+v+';color:'+v,'background-color,color')
for v in ['rgb(1 2 3 / .5)','red','#123','transparent','hsl(0 100% 50% / .25)']:
    c('box-shadow:0 0 5px '+v+';text-shadow:1px 1px '+v+';border-top-color:'+v+';outline:1px solid '+v,'box-shadow,text-shadow,border-top-color,outline')
c('margin:1px;margin-left:2px','margin,margin-left')
c('margin:0 auto;display:none','margin')
c('animation:a 1s,b 2s ease-in-out 1s infinite reverse forwards paused','animation')
c('animation:a 1s;animation-name:a,b','animation,animation-duration')
c('transition:opacity .3s ease-in-out,transform 1.2s cubic-bezier(.4,0,.2,1) 100ms','transition,transition-timing-function,transition-duration')
c('outline:2px dashed #0af;outline-offset:3px','outline,outline-offset')
c('line-height:1.5;font-size:13px','line-height')
c('font-size:13px;line-height:1.4','font,line-height')
c('font:italic 700 14px/1.2 "Segoe UI", Arial, sans-serif','font,font-family')
c('line-height:normal','line-height')
c('line-height:20px','line-height')
c('line-height:2em;font-size:10px','line-height')
c('line-height:150%;font-size:10px','line-height')
c('background:#fff url(x.png) no-repeat 50% 50% / cover','background-repeat,background-position,background-size')
c('background:linear-gradient(to bottom,#fff 0%,rgba(0,0,0,.5) 100%)','background-image')
c('background:red;background-size:10px','background-size')
c('background-position-x:right;background-position-y:bottom','background-position')
c('background-repeat:repeat no-repeat','background-repeat')
c('background-repeat:space space','background-repeat')
open('probe.txt','w').write('\n'.join(cases)+'\n')
js=lambda l:l
lines=cases
open('probe_chrome.html','w').write('<!doctype html><meta charset=utf-8><body style="margin:0"><pre id=o></pre><div id=t></div><script>const L='+json.dumps(lines)+';const out=[];const t=document.getElementById("t");for(const l of L){const [css,props]=l.split("|");t.removeAttribute("style");t.setAttribute("style",css);const c=getComputedStyle(t);out.push(css+" => "+props.split(",").map(p=>p+"="+c.getPropertyValue(p)).join(" ; ")+" ; ");}document.getElementById("o").textContent=out.join("\\n");</script>')
print(len(cases))
