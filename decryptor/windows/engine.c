// QuickJS-NG without quickjs-libc. No file, network, module loader or host callbacks.
#include "quickjs.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#define API __declspec(dllexport)
typedef struct {
    JSRuntime *runtime;
    JSContext *ctx;
    JSValue global;
    JSValue part;
    const char *error;
} Engine;

static int failed(Engine *engine) {
    JSValue ex=JS_GetException(engine->ctx);
    engine->error=JS_ToCString(engine->ctx,ex);
    JS_FreeValue(engine->ctx,ex);
    return 0;
}
API Engine *engine_create(void){
    Engine *e=calloc(1,sizeof(*e));
    if(!e)return NULL;
    e->runtime=JS_NewRuntime();
    if(!e->runtime){free(e);return NULL;}
    JS_SetMemoryLimit(e->runtime,768u<<20);
    JS_SetMaxStackSize(e->runtime,2u<<20);
    e->ctx=JS_NewContext(e->runtime);
    if(!e->ctx){JS_FreeRuntime(e->runtime);free(e);return NULL;}
    e->global=JS_GetGlobalObject(e->ctx);
    e->part=JS_UNDEFINED;
    return e;
}
API int engine_put(Engine *e,int index,const unsigned char *data,int length){
    char key[32];
    snprintf(key,sizeof(key),"part%d",index);
    JSValue v=JS_NewArrayBufferCopy(e->ctx,data,(size_t)length);
    if(JS_IsException(v)||JS_SetPropertyStr(e->ctx,e->global,key,v)<0)return failed(e);
    return 1;
}
API int engine_run(Engine *e,const char *script,int size){
    if(script[size]!=0)return 0;
    JSValue result=JS_Eval(e->ctx,script,(size_t)size,"brax.js",JS_EVAL_TYPE_GLOBAL);
    if(JS_IsException(result))return failed(e);
    JS_FreeValue(e->ctx,result);
    JSContext *ctx;
    int r;
    while((r=JS_ExecutePendingJob(e->runtime,&ctx))>0){}
    return r<0?failed(e):1;
}
API const char *engine_error(Engine *e){return e->error;}
API const unsigned char *engine_read(Engine *e,int index,int *length){
    const char *keys[]={"report","archive","modified"};
    *length=0;
    if(index<0||index>2)return NULL;
    JS_FreeValue(e->ctx,e->part);
    e->part=JS_GetPropertyStr(e->ctx,e->global,keys[index]);
    if(JS_IsUndefined(e->part)||JS_IsNull(e->part))return NULL;
    size_t n=0;
    unsigned char *data=JS_GetArrayBuffer(e->ctx,&n,e->part);
    if(!data||n>(512u<<20))return NULL;
    *length=(int)n;
    return data;
}
API void engine_free(Engine *e){
    if(e->error)JS_FreeCString(e->ctx,e->error);
    JS_FreeValue(e->ctx,e->part);
    JS_FreeValue(e->ctx,e->global);
    JS_FreeContext(e->ctx);
    JS_FreeRuntime(e->runtime);
    free(e);
}
