#!/usr/bin/env python3
# BunoTunner - gera os shaders do Vulkan (src/Recursos/Vulkan/*.spv) a partir de src/Recursos/Gpu/fibra.txt
# O OpenGL e o DirectX 12 compilam esse mesmo texto ao abrir o teste; o Vulkan so aceita o binario pronto.
# Rodar sempre que o fibra.txt mudar. Precisa do glslangValidator (pacote glslang-tools) e, se houver, do spirv-opt (spirv-tools).
import os, subprocess, tempfile, shutil, hashlib
R = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'src', 'Recursos')
FONTE = open(os.path.join(R, 'Gpu', 'fibra.txt'), encoding='utf-8').read() + '\n'
CAB = '''#version 450
#define V2 vec2
#define V3 vec3
#define V4 vec4
#define OUT out
#define CTE const
#define LACO
#define TEX(t,uv) textureLod(t,uv,0.0)
#define UVT(n) vec2((n).x*0.5+0.5,0.5-(n).y*0.5)
#define PROJ(z) (60.0/59.9*((z)-0.1))
#define PROF(z) (PROJ(z)/(z))
#define POSP(xy,z) vec4((xy)*vec2(1.0,-1.0),PROJ(z),z)
#define POSN(xy,z) vec4((xy)*vec2(1.0,-1.0),z,1.0)
layout(push_constant) uniform PC { vec4 K0; vec4 K1; vec4 K2; vec4 K3; vec4 K4; vec4 K5; vec4 K6; };
layout(set=0,binding=0) uniform sampler2D T0; layout(set=0,binding=1) uniform sampler2D T1; layout(set=0,binding=2) uniform sampler2D T2; layout(set=0,binding=3) uniform sampler2D T3;
'''
def var(d): return 'layout(location=0) %s vec4 vA; layout(location=1) %s vec4 vB; layout(location=2) %s vec4 vC; layout(location=3) flat %s vec4 vD; layout(location=4) %s vec2 vS;\n' % ((d,) * 5)
TELA = 'layout(location=0) in vec2 vN; layout(location=0) out vec4 o; '
FV = 'layout(location=0) in vec4 iR; layout(location=1) in vec4 iG;\n' + var('out') + 'void main(){ fioV(iR,iG,gl_VertexIndex,gl_Position,vA,vB,vC,vD,vS); }\n'
S = {
 'fv0': ('vert', '#define FIO_V\n' + FONTE + FV),
 'fv1': ('vert', '#define USA_SOMBRA\n#define FIO_V\n' + FONTE + FV),
 'ff': ('frag', '#define FIO_F\n' + FONTE + var('in') + 'layout(location=0) out vec4 o; void main(){ o=fioF(vA,vB,vC,vD,vS); }\n'),
 'sf': ('frag', '#define SOM_F\n' + FONTE + var('in') + 'layout(location=0) out vec4 o; layout(location=1) out vec4 o1; void main(){ somF(vA,vC,o,o1); }\n'),
 'tv': ('vert', 'layout(location=0) out vec2 vN; void main(){ vN=vec2(float((gl_VertexIndex<<1)&2),float(gl_VertexIndex&2))*2.0-1.0; gl_Position=POSN(vN,0.0); }\n'),
 'cf': ('frag', '#define USA_SOMBRA\n#define CENA_F\n' + FONTE + TELA + 'void main(){ float p; cenaF(vN,o,p); gl_FragDepth=p; }\n'),
 'rf': ('frag', '#define REDUZ_F\n' + FONTE + TELA + 'void main(){ o=reduzF(vN); }\n'),
 'bf': ('frag', '#define BORRA_F\n' + FONTE + TELA + 'void main(){ o=borraF(vN); }\n'),
 'zf': ('frag', '#define FINAL_F\n' + FONTE + TELA + 'void main(){ o=finalF(vN,gl_FragCoord.xy); }\n'),
}
os.makedirs(os.path.join(R, 'Vulkan'), exist_ok=True)
for n, (tipo, src) in S.items():
    with tempfile.TemporaryDirectory() as t:
        a, b = os.path.join(t, n + '.' + tipo), os.path.join(t, n + '.spv'); open(a, 'w', encoding='utf-8').write(CAB + src)
        subprocess.run(['glslangValidator', '-V', '--target-env', 'vulkan1.0', '-g0', a, '-o', b], check=True, stdout=subprocess.DEVNULL)
        if shutil.which('spirv-opt'): subprocess.run(['spirv-opt', '-O', '--strip-debug', b, '-o', b], check=True)
        if shutil.which('spirv-val'): subprocess.run(['spirv-val', '--target-env', 'vulkan1.0', b], check=True)
        shutil.copy(b, os.path.join(R, 'Vulkan', n + '.spv')); print(n, os.path.getsize(b), 'bytes')
# marca de qual fibra.txt os .spv vieram (tests/Testes.cs confere)
open(os.path.join(R, 'Vulkan', 'fibra.sha'), 'w', newline='\n').write(hashlib.sha256(open(os.path.join(R, 'Gpu', 'fibra.txt'), 'rb').read().replace(b'\r', b'')).hexdigest() + '\n')
