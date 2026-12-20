import { describe, expect, it } from 'vitest'
import { copyExercise, delivery, duplicateTitle, type Entry } from './procedure'

const target={courseKey:'messaging',chapterKey:'delivery',conceptKey:'ack'}
const published=delivery(target)
const input={...published,title:{ru:'Отложенная доставка',en:'Deferred delivery'}}
const original:Entry={id:'a',input,published,revision:1,versionToken:'v2',hasDraft:true}

describe('chapter exercise titles',()=>{
  it('reserves both the published and draft titles until the revision changes',()=>{
    expect(duplicateTitle({...input,title:{ru:'Новое',en:' ORDER DELIVERY FAILURE '}},[original])).toBe(true)
    expect(duplicateTitle({...input,title:{ru:'отложенная доставка',en:'Example'}},[original])).toBe(true)
    expect(duplicateTitle(input,[original],original.id)).toBe(false)
    expect(duplicateTitle({...input,target:{...target,chapterKey:'routing'}},[original])).toBe(false)
  })
  it('creates distinct copies while retaining the source and its dependencies',()=>{
    const first=copyExercise(input,[original])
    const entries=[original,{...original,id:'b',published:null,input:first}]
    const second=copyExercise(input,entries)
    expect(duplicateTitle(second,entries)).toBe(false)
    expect(second.actions).toEqual(published.actions)
    expect(original.input.title.en).toBe('Deferred delivery')
  })
})
