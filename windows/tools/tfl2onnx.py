# 把 MediaPipe 的小模型（.tflite）转成 ONNX。只认这些模型里用到的几种运算，遇到别的直接报错。
# 里面统一用 NCHW（ONNX 的习惯）；输入、输出保持和 tflite 一样的 NHWC 形状，用的人感觉不到区别。
import sys
import numpy as np
import onnx
from onnx import helper, TensorProto, numpy_helper
import tflite

src, dst = sys.argv[1], sys.argv[2]
buf = open(src, 'rb').read()
m = tflite.Model.GetRootAsModel(buf, 0)
g = m.Subgraphs(0)
OP = {v: k for k, v in tflite.BuiltinOperator.__dict__.items() if not k.startswith('_')}
NP = {tflite.TensorType.FLOAT32: np.float32, tflite.TensorType.FLOAT16: np.float16, tflite.TensorType.INT32: np.int32}

def tname(i): return 't%d' % i
def shape(i): t = g.Tensors(i); return [int(x) for x in t.ShapeAsNumpy()] if t.ShapeLength() else []

def const(i):
    t = g.Tensors(i)
    b = m.Buffers(t.Buffer())
    if b.DataLength() == 0: return None
    return np.frombuffer(b.DataAsNumpy().tobytes(), dtype=NP[t.Type()]).reshape(shape(i))

nodes, inits = [], []
consts = {}     # 张量编号 → numpy（原来的 tflite 排列）
nchw = set()    # 哪些激活张量已经是 NCHW
counter = [0]
def fresh(p): counter[0] += 1; return '%s_%d' % (p, counter[0])
def init(arr, p='c'):
    n = fresh(p); inits.append(numpy_helper.from_array(np.ascontiguousarray(arr.astype(np.float32) if arr.dtype != np.int64 else arr), n)); return n

for i in range(g.TensorsLength()):
    c = const(i)
    if c is not None: consts[i] = c.astype(np.float32) if c.dtype == np.float16 else c

def act(out, fused):
    if fused == 0: return out
    n = fresh('act')
    if fused == 1: nodes.append(helper.make_node('Relu', [n], [out]))
    elif fused == 3: nodes.append(helper.make_node('Clip', [n, init(np.array(0, np.float32)), init(np.array(6, np.float32))], [out]))
    else: raise SystemExit('不认识的激活 %d' % fused)
    return n

def same_pads(in_hw, k, s, d=(1, 1)):
    pads = []
    for x, kk, ss, dd in zip(in_hw, k, s, d):
        ke = (kk - 1) * dd + 1
        out = (x + ss - 1) // ss
        tot = max((out - 1) * ss + ke - x, 0)
        pads.append((tot // 2, tot - tot // 2))
    return [pads[0][0], pads[1][0], pads[0][1], pads[1][1]]

def to_nhwc(i):
    """一个 NCHW 激活 → NHWC 名字（给改形状、输出用）"""
    n = fresh('nhwc'); nodes.append(helper.make_node('Transpose', [tname(i)], [n], perm=[0, 2, 3, 1])); return n

# 输入：NHWC → NCHW
inputs, outputs = [], []
for k in range(g.InputsLength()):
    i = g.Inputs(k); s = shape(i); nm = g.Tensors(i).Name().decode()
    inputs.append(helper.make_tensor_value_info(nm, TensorProto.FLOAT, s))
    nodes.append(helper.make_node('Transpose', [nm], [tname(i)], perm=[0, 3, 1, 2])); nchw.add(i)

seen = {}
for k in range(g.OperatorsLength()):
    op = g.Operators(k); oc = m.OperatorCodes(op.OpcodeIndex())
    name = OP[max(oc.BuiltinCode(), oc.DeprecatedBuiltinCode())]
    seen[name] = seen.get(name, 0) + 1
    ins = [op.Inputs(j) for j in range(op.InputsLength())]
    out = op.Outputs(0)
    opt = op.BuiltinOptions()

    if name == 'DEQUANTIZE':
        consts[out] = consts[ins[0]].astype(np.float32); continue

    if name in ('CONV_2D', 'DEPTHWISE_CONV_2D'):
        o = (tflite.Conv2DOptions if name == 'CONV_2D' else tflite.DepthwiseConv2DOptions)(); o.Init(opt.Bytes, opt.Pos)
        w = consts[ins[1]]                       # conv: [O,kh,kw,I]；depthwise: [1,kh,kw,C]
        cin = shape(ins[0])[3]
        if name == 'CONV_2D': W = w.transpose(0, 3, 1, 2); group = 1
        else: W = w.transpose(3, 0, 1, 2); group = cin
        kh, kw = w.shape[1], w.shape[2]
        s = (o.StrideH(), o.StrideW()); d = (o.DilationHFactor(), o.DilationWFactor())
        pads = same_pads(shape(ins[0])[1:3], (kh, kw), s, d) if o.Padding() == tflite.Padding.SAME else [0, 0, 0, 0]
        args = [tname(ins[0]), init(W, 'w')]
        if len(ins) > 2 and ins[2] >= 0: args.append(init(consts[ins[2]], 'b'))
        nodes.append(helper.make_node('Conv', args, [act(tname(out), o.FusedActivationFunction())],
                                      kernel_shape=[kh, kw], strides=list(s), dilations=list(d), pads=pads, group=group))
        nchw.add(out); continue

    if name == 'MAX_POOL_2D':
        o = tflite.Pool2DOptions(); o.Init(opt.Bytes, opt.Pos)
        k2 = (o.FilterHeight(), o.FilterWidth()); s = (o.StrideH(), o.StrideW())
        pads = same_pads(shape(ins[0])[1:3], k2, s) if o.Padding() == tflite.Padding.SAME else [0, 0, 0, 0]
        nodes.append(helper.make_node('MaxPool', [tname(ins[0])], [act(tname(out), o.FusedActivationFunction())],
                                      kernel_shape=list(k2), strides=list(s), pads=pads))
        nchw.add(out); continue

    if name == 'PRELU':
        a = consts[ins[1]]
        C = shape(ins[0])[3]
        a = np.broadcast_to(a.reshape(-1)[-C:] if a.size >= C else np.full(C, a.reshape(-1)[0]), (C,)).reshape(C, 1, 1)
        nodes.append(helper.make_node('PRelu', [tname(ins[0]), init(a, 'alpha')], [tname(out)])); nchw.add(out); continue

    if name == 'LOGISTIC':
        nodes.append(helper.make_node('Sigmoid', [tname(ins[0])], [tname(out)]))
        if ins[0] in nchw: nchw.add(out)
        continue

    if name == 'RELU':
        nodes.append(helper.make_node('Relu', [tname(ins[0])], [tname(out)])); nchw.add(out); continue

    if name == 'ADD':
        o = tflite.AddOptions(); o.Init(opt.Bytes, opt.Pos)
        args = []
        for j in ins:
            if j in consts:
                c = consts[j]
                if c.ndim == 4: c = c.transpose(0, 3, 1, 2)
                elif c.ndim == 1: c = c.reshape(-1, 1, 1)
                args.append(init(c))
            else:
                if j not in nchw: raise SystemExit('ADD 的输入不是 NCHW')
                args.append(tname(j))
        nodes.append(helper.make_node('Add', args, [act(tname(out), o.FusedActivationFunction())])); nchw.add(out); continue

    if name == 'PAD':
        p = consts[ins[1]].astype(np.int64)     # [4,2]，NHWC 顺序
        order = [0, 3, 1, 2]
        pads = [int(p[a][0]) for a in order] + [int(p[a][1]) for a in order]
        nodes.append(helper.make_node('Pad', [tname(ins[0]), init(np.array(pads, np.int64), 'pads')], [tname(out)], mode='constant'))
        nchw.add(out); continue

    if name == 'RESHAPE':
        x = to_nhwc(ins[0]) if ins[0] in nchw else tname(ins[0])
        nodes.append(helper.make_node('Reshape', [x, init(np.array(shape(out), np.int64), 'shape')], [tname(out)])); continue

    if name == 'CONCATENATION':
        o = tflite.ConcatenationOptions(); o.Init(opt.Bytes, opt.Pos)
        if any(j in nchw for j in ins): raise SystemExit('只支持拼接改过形状的张量')
        axis = o.Axis()
        nodes.append(helper.make_node('Concat', [tname(j) for j in ins], [act(tname(out), o.FusedActivationFunction())], axis=axis)); continue

    raise SystemExit('不认识的运算 %s' % name)

for k in range(g.OutputsLength()):
    i = g.Outputs(k); nm = g.Tensors(i).Name().decode()
    src_name = to_nhwc(i) if i in nchw else tname(i)
    nodes.append(helper.make_node('Identity', [src_name], [nm]))
    outputs.append(helper.make_tensor_value_info(nm, TensorProto.FLOAT, shape(i)))

model = helper.make_model(helper.make_graph(nodes, 'mediapipe', inputs, outputs, inits),
                          opset_imports=[helper.make_opsetid('', 13)], producer_name='tufty-tfl2onnx')
model.ir_version = 8
onnx.checker.check_model(model)
onnx.save(model, dst)
print('ok', dst, seen)
