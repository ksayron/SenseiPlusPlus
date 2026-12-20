import { ApiError, request } from '../../api'

export async function labFetch(standalone:boolean,path:string,init?:RequestInit) {
  if(standalone) return fetch(path,init)
  try {
    const value=await request('/api/v1/practice/lab'+path,init,true)
    return Response.json(value)
  } catch(error) {
    if(error instanceof ApiError && error.status===409) return new Response(null,{status:409})
    throw error
  }
}
