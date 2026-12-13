# 字体候选（W5）

Windows 没有自带的中文 / 韩文圆体，陶土标题的宋体也偏细，所以考虑随 App 带几款免费字体。
下载的字体放在仓库外面：`文档\Tufty-fonts\`（每款一个子文件夹），不进仓库。
对比图：`TuftyProto --font-lab <输出文件夹>`。

| 文件夹 | 字体 | 用在哪 | 许可 | 来源 |
|---|---|---|---|---|
| rhr-cn | Resource Han Rounded CN（思源圆体） | 中文圆体 | SIL OFL 1.1 | github.com/CyanoHao/Resource-Han-Rounded v0.990 |
| rhr-kr | Resource Han Rounded KR | 韩文圆体 | SIL OFL 1.1 | 同上 |
| varela | Varela Round | 英文、数字圆体 | SIL OFL 1.1 | github.com/google/fonts ofl/varelaround |
| mplus | M PLUS Rounded 1c | 英文圆体候选（没选：标点是全角的） | SIL OFL 1.1 | github.com/google/fonts ofl/mplusrounded1c |
| shs-cn | Source Han Serif CN（思源宋体） | 陶土标题的中文 | SIL OFL 1.1 | github.com/adobe-fonts/source-han-serif 2.003R |
| shs-kr | Source Han Serif KR | 陶土标题的韩文 | SIL OFL 1.1 | 同上 |
| huninn | jf open 粉圆 | 中文圆体候选（没选：标点是台湾写法，放在格子中间） | SIL OFL 1.1 | github.com/justfont/open-huninn-font v2.1 |
| gowundodum | Gowun Dodum | 韩文圆体候选（没选：只有一种粗细） | SIL OFL 1.1 | github.com/google/fonts ofl/gowundodum |
| jua | Jua | 韩文圆体候选（没选：太粗） | SIL OFL 1.1 | github.com/google/fonts ofl/jua |

注意：电脑上装的 Noto Serif SC 是「可变粗细」字体，WPF 只用得到普通粗细，所以要带固定粗细的版本（上面的 shs-cn / shs-kr）。
