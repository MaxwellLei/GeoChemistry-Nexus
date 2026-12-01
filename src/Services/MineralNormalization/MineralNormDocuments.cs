using System.Collections.Generic;
using System.Linq;
using GeoChemistryNexus.Services.Geochemistry;

namespace GeoChemistryNexus.Services.MineralNormalization;

/// <summary>标准矿物计算（CIPW / Niggli）的说明文档，结构与地球化学模块的说明文档一致。</summary>
public static class MineralNormDocuments
{
    private static string L(string zh, string en) => GeoText.Pick(zh, en);

    private static DocTable Table(string[] head, params string[][] rows) => new(head, rows);

    public static ToolDocument Cipw() => new()
    {
        Title = L("CIPW 标准矿物计算", "CIPW normative mineral calculation"),
        Subtitle = "Cross–Iddings–Pirsson–Washington · Cross et al., 1902",
        Summary = L("CIPW 标准矿物根据全岩氧化物成分，按固定优先顺序把氧化物分配到一组理想化的标准矿物中，得到可与其他岩石对比的矿物组合，常用于岩石分类与对比研究。它是由化学成分推算的理论组合，不是实测的矿物含量。",
            "The CIPW norm distributes whole-rock oxides among a set of idealised standard minerals in a fixed priority order. The result is a theoretical mineral assemblage that can be compared between rocks, mainly for classification and comparison. It is calculated from chemistry and is not a measured modal composition."),
        FigureCaption = "",
        Formula = "oxides (wt%) → anhydrous normalisation (Σ = 100) → moles → fixed-order allocation → standard minerals (wt%)",
        Explanation = L("分配顺序固定：先形成磷灰石、方解石等挥发分相关矿物，再形成长石和碱性硅酸盐，然后是铁氧化物，最后是暗色硅酸盐。若 SiO₂ 不足，则按去硅反应把长石、辉石等替换为硅不饱和矿物。",
            "The allocation order is fixed: volatile-related minerals such as apatite and calcite come first, then feldspars and alkali silicates, then iron oxides, and finally mafic silicates. If SiO₂ is insufficient, desilication reactions replace feldspars and pyroxenes with silica-undersaturated minerals."),
        Scenes =
        [
            L("火成岩的化学分类与对比（如 QAPF 之外的化学指标）", "Chemical classification and comparison of igneous rocks, for example chemical indices other than QAPF"),
            L("估算岩石的理论矿物组合与硅饱和程度", "Estimating the theoretical mineral assemblage and silica saturation of a rock"),
            L("作为地质过程与岩浆演化讨论的参考数据", "Reference data for discussing geological processes and magma evolution"),
        ],
        ExtraBlocks =
        [
            new DocBlock(L("计算流程", "Calculation steps"), Items:
            [
                L("无水归一化：去掉负值，把全部氧化物归一化到合计 100%。", "Anhydrous normalisation: remove negative values and normalise all oxides to a total of 100%."),
                L("铁的处理：有 FeO 与 Fe₂O₃ 时直接使用；只有 FeOₜ 时按 Fe³⁺/Fe 比例（默认 0.15）拆分；MnO 按 FeO 当量并入 FeO。", "Iron: use FeO and Fe₂O₃ directly if both are given; if only FeOₜ is given, split it with the Fe³⁺/Fe ratio (default 0.15); MnO is added to FeO as an equivalent."),
                L("挥发分矿物：形成磷灰石 (Ap)、方解石 (Cc)、萤石 (Fl)、黄铁矿 (Py)、石盐 (Hl)、芒硝 (Th)。", "Volatile-related minerals: apatite (Ap), calcite (Cc), fluorite (Fl), pyrite (Py), halite (Hl), thenardite (Th)."),
                L("副矿物：锆石 (Z)、铬铁矿 (Cm)、钛铁矿 (Ilm)。", "Accessory minerals: zircon (Z), chromite (Cm), ilmenite (Ilm)."),
                L("长石与残余碱：正长石 (Or)、钠长石 (Ab)、钙长石 (An)、刚玉 (Cor)、霓石 (Ac)；剩余 Na、K 分别形成偏硅酸钠 (ns)、偏硅酸钾 (ks)。", "Feldspars and residual alkalis: orthoclase (Or), albite (Ab), anorthite (An), corundum (Cor), acmite (Ac); remaining Na and K form sodium metasilicate (ns) and potassium metasilicate (ks)."),
                L("榍石与金红石：榍石 (Tn) 只使用钙长石分配后剩余的 CaO，剩余 TiO₂ 记为金红石 (Ru)。", "Titanite and rutile: titanite (Tn) uses only the CaO left after anorthite; the remaining TiO₂ is reported as rutile (Ru)."),
                L("铁氧化物：磁铁矿 (Mt)，再由剩余 Fe₂O₃ 形成赤铁矿 (Hm)。", "Iron oxides: magnetite (Mt), then hematite (Hm) from the remaining Fe₂O₃."),
                L("暗色硅酸盐：透辉石 (Di)、钙铁辉石 (Hd)、顽火辉石 (En)、铁辉石 (Fs)；硅灰石 (Wo) 仅在无 Mg、Fe 时出现。", "Mafic silicates: diopside (Di), hedenbergite (Hd), enstatite (En), ferrosilite (Fs); wollastonite (Wo) appears only when no Mg or Fe is left."),
                L("硅饱和判断与校正：SiO₂ 有剩余则形成石英 (Q)；不足则进行去硅反应，结果为硅不饱和。", "Silica saturation check: if SiO₂ remains, quartz (Q) forms; if not, desilication reactions are applied and the rock is silica-undersaturated."),
            ]),
            new DocBlock(L("标准矿物与化学式", "Standard minerals and formulae"), Table:
                Table([L("矿物", "Mineral"), L("化学式（示意）", "Formula (sketch)"), L("说明", "Notes")],
                    [L("Q 石英", "Q quartz"), "SiO₂", L("硅过饱和时出现", "Appears when silica is oversaturated")],
                    [L("Or 正长石", "Or orthoclase"), "KAlSi₃O₈", L("K₂O 与 Al₂O₃ 结合", "K₂O combined with Al₂O₃")],
                    ["Ab / An", "NaAlSi₃O₈ / CaAl₂Si₂O₈", L("按 Na、Ca 分配", "Allocated by Na and Ca")],
                    ["Di / Hy", "CaMgSi₂O₆ / (Mg,Fe)SiO₃", L("Hy 由 En 与 Fs 组成", "Hy is made of En and Fs")],
                    [L("Ol 橄榄石", "Ol olivine"), "(Mg,Fe)₂SiO₄", L("硅不饱和时由 Hy 转化", "Formed from Hy when silica-undersaturated")],
                    ["Ne / Lc", "NaAlSiO₄ / KAlSi₂O₆", L("由 Ab、Or 去硅形成", "Formed from Ab and Or by desilication")],
                    ["Mt / Hm / Il", "Fe₃O₄ / Fe₂O₃ / FeTiO₃", L("铁氧化物与钛铁矿", "Iron oxides and ilmenite")],
                    ["Ap / Cc / Fl / Py", "Ca₅(PO₄)₃(F,OH) 等", L("挥发分相关矿物", "Volatile-related minerals")])),
        ],
        Inputs = Table([L("项目", "Item"), L("要求", "Requirement"), L("说明", "Notes")],
            [L("氧化物", "Oxides"), "wt%", L("SiO₂、TiO₂、Al₂O₃、Fe₂O₃、FeO、FeOₜ、MnO、MgO、CaO、Na₂O、K₂O、P₂O₅ 等", "SiO₂, TiO₂, Al₂O₃, Fe₂O₃, FeO, FeOₜ, MnO, MgO, CaO, Na₂O, K₂O, P₂O₅, etc.")]),
        Parameters = Table([L("参数", "Parameter"), L("默认", "Default"), L("说明", "Notes")],
            [L("Fe³⁺/Fe 比例", "Fe³⁺/Fe ratio"), "0.15", L("仅在只有 FeOₜ 时使用（Le Maitre, 2002）", "Used only when only FeOₜ is given (Le Maitre, 2002)")],
            [L("严格模式", "Strict mode"), L("关", "Off"), L("开启后，FeOₜ 与 FeO/Fe₂O₃ 同时存在将报错", "When on, giving FeOₜ together with FeO/Fe₂O₃ raises an error")]),
        Outputs = Table([L("输出", "Output"), L("形式", "Format"), L("说明", "Notes")],
            [L("摩尔数与质量百分比", "Moles and wt%"), "wt%", L("各标准矿物及其与输入总质量之比", "Each standard mineral and its share of the input mass")],
            [L("饱和状态", "Saturation state"), L("文字", "Text"), L("硅：过饱和 / 饱和 / 不饱和；铝：过铝 / 准铝 / 过碱", "Silica: oversaturated / saturated / undersaturated; alumina: peraluminous / metaluminous / peralkaline")],
            [L("质量平衡误差", "Mass balance error"), L("应接近 0", "Should be near 0"), L("检验标准矿物质量与输入是否守恒（计入 Py、Fl、Hl 释放的氧）", "Checks mass conservation, counting the oxygen released by Py, Fl and Hl")]),
        Notes =
        [
            L("标准矿物是理论组合，不等于薄片中观察到的实际矿物。", "The standard minerals are a theoretical assemblage and are not the modal minerals seen in thin section."),
            L("分配顺序会影响结果，尤其是铁、钛、钙的分配，解释时应与原始化学成分一起看。", "The allocation order affects the result, especially for Fe, Ti and Ca; interpret it together with the original chemistry."),
            L("只有 FeOₜ 时，Fe³⁺/Fe 比例会明显改变 Mt、Hm 与 Or、Ab 之间的比例，应结合实际情况设定。", "When only FeOₜ is given, the Fe³⁺/Fe ratio strongly changes the Mt–Hm and Or–Ab proportions; set it according to the actual conditions."),
            L("若输出提示“铁不一致”或“铁缺失”，结果的可靠性会下降。", "If the output reports “iron inconsistent” or “iron missing”, the result is less reliable."),
            L("硅亏损时的去硅反应遵循 Kelsey (1965) 等人的标准顺序，去硅后可能出现 Ol、Ne、Lc、Kp 等硅不饱和矿物。", "Desilication follows the standard sequence of Kelsey (1965) and may produce silica-undersaturated minerals such as Ol, Ne, Lc and Kp."),
        ],
        Reference = "Cross, W., Iddings, J. P., Pirsson, L. V., & Washington, H. S. (1902). Quantitative classification of igneous rocks. University of Chicago Press.\nKelsey, C. H. (1965). Calculation of the CIPW norm. Mineralogical Magazine, 34, 276–282.\nLe Maitre, R. W. (2002). Igneous Rocks: A Classification and Glossary of Terms. Cambridge University Press.",
    };

    public static ToolDocument Niggli() => new()
    {
        Title = L("Niggli 标准矿物计算", "Niggli normative mineral calculation"),
        Subtitle = "Barth–Niggli molecular norm (Catanorm) & Niggli values · Niggli, 1948; Barth, 1948",
        Summary = L("Barth–Niggli 分子标准矿物以阳离子摩尔比例为基数，减小 Fe 等重元素对体积比例的偏差，结果更接近薄片中的模态矿物。本模块同时给出经典尼格里参数（si、al、fm、c、alk、k、mg、qz）。",
            "The Barth–Niggli molecular norm uses cation molar proportions as its base, which reduces the bias that heavy elements such as Fe introduce into volume proportions, so results are closer to modal minerals in thin section. The module also gives the classical Niggli values (si, al, fm, c, alk, k, mg, qz)."),
        FigureCaption = "",
        Formula = "oxides wt% → ÷ molecular weight × cation number → cation milli-moles → normalise to 100",
        Explanation = L("分配顺序与 CIPW 类似，但单位是阳离子百分比，并采用 7 级连续去硅反应链处理硅亏损。",
            "The allocation order is similar to CIPW, but the unit is cation percent, and silica deficiency is handled by a seven-step continuous desilication chain."),
        Scenes =
        [
            L("需要更接近模态矿物比例的岩石化学计算", "Rock chemistry calculations that should approximate modal mineral proportions"),
            L("硅饱和程度与尼格里参数的判断", "Judging silica saturation and the Niggli values"),
            L("与 CIPW 结果做对比，检验铁价态选择的影响", "Comparing with CIPW to test the effect of the chosen iron oxidation state"),
        ],
        ExtraBlocks =
        [
            new DocBlock(L("计算流程", "Calculation steps"), Items:
            [
                L("铁的价态拆分：有 Fe₂O₃ 与 FeO 时直接使用；只有 FeOₜ 或只有其中一种时，按 Fe³⁺/Fe（默认 0.15）拆分。", "Iron valence split: use Fe₂O₃ and FeO directly if both are given; if only FeOₜ or only one of them is given, split with Fe³⁺/Fe (default 0.15)."),
                L("尼格里参数：以 al + fm + c + alk = 100 计算 si、al、fm、c、alk、ti、p，并给出 k、mg、qz。", "Niggli values: with al + fm + c + alk = 100, compute si, al, fm, c, alk, ti, p, and give k, mg, qz."),
                L("阳离子归一化：各氧化物阳离子摩尔数求和后归一为 100。", "Cation normalisation: sum the cation moles of all oxides and normalise to 100."),
                L("铝饱和判断：Al 大于 Na + K + Ca 为过铝；大于 Na + K 为准铝；否则为过碱。", "Alumina saturation: Al greater than Na + K + Ca is peraluminous; greater than Na + K is metaluminous; otherwise peralkaline."),
                L("分配矿物：CO₂ → 方解石 (Cc)；P、F → 磷灰石 (Ap)、萤石 (Fr)；S → 黄铁矿 (Py)；Ti → 钛铁矿 (Il)；K、Na、Al → Or、Ab、Ac；Ca → An；余 Al → 刚玉 (C)；余 Ti → 榍石 (Tn) 与金红石 (Ru)。", "Minerals: CO₂ → calcite (Cc); P, F → apatite (Ap), fluorite (Fr); S → pyrite (Py); Ti → ilmenite (Il); K, Na, Al → Or, Ab, Ac; Ca → An; residual Al → corundum (C); residual Ti → titanite (Tn) and rutile (Ru)."),
                L("辉石与橄榄石：Fe³⁺ 生成磁铁矿 (Mt) 与赤铁矿 (Hm)；Ca、Mg、Fe²⁺ 形成 Wo、En、Fs；En 与 Fs 合为紫苏辉石 (Hy)，Wo 与 Hy 结合为透辉石 (Di)。", "Pyroxenes and olivine: Fe³⁺ forms magnetite (Mt) and hematite (Hm); Ca, Mg, Fe²⁺ form Wo, En, Fs; En and Fs combine into hypersthene (Hy); Wo and Hy combine into diopside (Di)."),
                L("硅饱和判断：剩余 Si ≥ 0 时形成石英 (Q)；Si < 0 时进入去硅链。", "Silica saturation: if remaining Si ≥ 0, quartz (Q) forms; if Si < 0, the desilication chain is applied."),
                L("7 级去硅链：Hy → Ol，Tn → Pf，Ab → Ne，Or → Lc，Lc → Kp，Wo → Cs，Di → Cs + Ol，按顺序消耗亏损量。", "Seven-step desilication chain: Hy → Ol, Tn → Pf, Ab → Ne, Or → Lc, Lc → Kp, Wo → Cs, Di → Cs + Ol, consuming the deficit in order."),
            ]),
            new DocBlock(L("标准矿物与端元", "Standard minerals and end-members"), Table:
                Table([L("矿物", "Mineral"), L("含义", "Meaning")],
                    ["Q", L("石英，硅过饱和时出现", "Quartz; appears when silica is oversaturated")],
                    ["C", L("刚玉，余 Al 形成", "Corundum; formed from residual Al")],
                    ["Or / Ab / An（Plag）", L("正长石 / 钠长石 / 钙长石；Plag = Ab + An", "Orthoclase / albite / anorthite; Plag = Ab + An")],
                    ["Lc / Ne / Kp", L("白榴石 / 霞石 / 钾霞石，硅不饱和时出现", "Leucite / nepheline / kalsilite; appear when silica-undersaturated")],
                    ["Di / Hy / Ol / Wo", L("透辉石 / 紫苏辉石 / 橄榄石 / 硅灰石", "Diopside / hypersthene / olivine / wollastonite")],
                    ["Mt / Hm / Il / Tn / Ru", L("磁铁矿 / 赤铁矿 / 钛铁矿 / 榍石 / 金红石", "Magnetite / hematite / ilmenite / titanite / rutile")],
                    ["Ap / Fr / Py / Cc", L("磷灰石 / 萤石 / 黄铁矿 / 方解石", "Apatite / fluorite / pyrite / calcite")],
                    ["En%、Fs%、Fo%、Fa%、An%、Mgr", L("端元比例，Mgr 为镁指数 Mg/(Mg+Fe²⁺)×100", "End-member proportions; Mgr = Mg/(Mg+Fe²⁺)×100")])),
            new DocBlock(L("尼格里参数", "Niggli values"), Table:
                Table([L("参数", "Parameter"), L("定义", "Definition")],
                    ["si", L("Si 占 base 的比例（base = al + fm + c + alk）", "Si as a share of base (base = al + fm + c + alk)")],
                    ["al / fm / c / alk", L("Al、Fe²⁺ + 2Fe³⁺ + Mn + Mg、Ca、Na + K 的比例", "Shares of Al, Fe²⁺ + 2Fe³⁺ + Mn + Mg, Ca, Na + K")],
                    ["ti / p", L("Ti、P 占 base 的比例", "Shares of Ti and P in base")],
                    ["k", "K / (Na + K)"],
                    ["mg", "Mg / (Mg + Fe²⁺ + 2Fe³⁺ + Mn)"],
                    ["qz", L("Al > alk 时 qz = si − (100 + 4al)，否则 qz = si − (100 + 3al + alk)", "qz = si − (100 + 4al) if Al > alk; otherwise qz = si − (100 + 3al + alk)")])),
        ],
        Inputs = Table([L("项目", "Item"), L("要求", "Requirement"), L("说明", "Notes")],
            [L("氧化物", "Oxides"), "wt%", L("SiO₂、TiO₂、Al₂O₃、Fe₂O₃、FeO、FeOₜ、MnO、MgO、CaO、Na₂O、K₂O、CO₂、P₂O₅、F、S", "SiO₂, TiO₂, Al₂O₃, Fe₂O₃, FeO, FeOₜ, MnO, MgO, CaO, Na₂O, K₂O, CO₂, P₂O₅, F, S")]),
        Parameters = Table([L("参数", "Parameter"), L("默认", "Default"), L("说明", "Notes")],
            [L("Fe³⁺/Fe 比例", "Fe³⁺/Fe ratio"), "0.15", L("缺少实测价态时使用", "Used when measured valence is missing")]),
        Outputs = Table([L("输出", "Output"), L("形式", "Format"), L("说明", "Notes")],
            [L("标准矿物", "Standard minerals"), L("阳离子百分比", "Cation %"), L("标准矿物及其和 Sum", "Standard minerals and their sum")],
            [L("尼格里参数与端元", "Niggli values and end-members"), L("数值", "Values"), L("si、al、fm、c、alk、k、mg、qz 及 En%、Fo% 等", "si, al, fm, c, alk, k, mg, qz, and En%, Fo%, etc.")],
            [L("去硅记录", "Desilication record"), L("文字", "Text"), L("逐步显示发生的去硅反应", "Step-by-step desilication reactions")]),
        Notes =
        [
            L("Niggli 结果以阳离子百分比表示，与 CIPW 的质量百分比不能直接比较。", "Niggli results are in cation percent and cannot be compared directly with CIPW wt%."),
            L("去硅链的顺序是固定的，前一步未能完全消除亏损时才进入后一步。", "The desilication chain has a fixed order; a later step is used only when the earlier step cannot remove the whole deficit."),
            L("Sum 为标准矿物阳离子百分比之和（Plag 只计一次，不重复计 Ab、An）。", "Sum is the total of standard-mineral cation percents; Plag is counted once and Ab, An are not counted twice."),
        ],
        Reference = "Niggli, P. (1948). Gesteine und Minerallagerstätten. Birkhäuser, Basel.\nBarth, T. F. W. (1948). The distribution of oxygen in the lithosphere. The Journal of Geology, 56(1), 41–49.\nJanoušek, V., Farrow, C. M., & Erban, V. (2006). Interpretation of whole-rock geochemical data in igneous geochemistry: introducing Geochemical Data Toolkit (GCDkit). Journal of Petrology, 47(6), 1255–1259.\nLe Maitre, R. W. (2002). Igneous Rocks: A Classification and Glossary of Terms. Cambridge University Press.",
    };
}
