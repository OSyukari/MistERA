--Mist Era: shared helpers for ERA cards (Docs/OCG/EraCards_OnCore.md).
--Loaded into every duel after procedure.lua. The core already defines the Era table (Era.Get) and Stage
--(Stage.Notify / Stage.Ask); this file adds to them.
Era=Era or {}

--Blue Archive schools and clubs are distinct from similarly named OCG series.
Era.SET_BLUEARCHIVE=0xe20
Era.SET_MILLENNIUM=0xe21
Era.SET_CC=0xe22
Era.SET_SEMINAR=0xe23
Era.SET_TRINITY=0xe24
Era.SET_JUSTICETASKFORCE=0xe25
Era.SET_REMEDIALKNIGHTS=0xe26
Era.SET_SISTERHOOD=0xe27
Era.SET_TEAPARTY=0xe28
Era.SET_GEHENNA=0xe29
Era.SET_GOURMETRESEARCH=0xe2a
Era.SET_HOTSPRINGSDEPT=0xe2b
Era.SET_PREFECTTEAM=0xe2c

--Native EFFECT_CHANGE_LINK. This changes the live rating, preserving the printed arrows.
EFFECT_CHANGE_LINK=382
EFFECT_CANNOT_BE_RITUAL_MATERIAL=383
EFFECT_ERA_FREE_EX_ZONE=384
EFFECT_FLAG2_PENDULUM_CSPELL=0x10
ERA_DESC_ACTIVATE_CSPELL=1168

--ERA Pendulum helper: allow non-Pendulum-Summon card effects to Special Summon face-up Extra Deck
--Pendulum Monsters as if face-down in MR5 (any MMZ or EMZ) without affecting Pendulum Summons.
local function attachFreeExZone(targets)
	local added={}
	local function mark(tc)
		if tc and tc:IsLocation(LOCATION_EXTRA) and tc:IsFaceup() and tc:IsType(TYPE_PENDULUM) then
			local e=Effect.CreateEffect(tc)
			e:SetType(EFFECT_TYPE_SINGLE)
			e:SetCode(EFFECT_ERA_FREE_EX_ZONE)
			e:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE+EFFECT_FLAG_IGNORE_IMMUNE)
			e:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e,true)
			added[#added+1]=e
		end
	end
	if aux.GetValueType(targets)=="Card" then
		mark(targets)
	elseif aux.GetValueType(targets)=="Group" then
		for tc in aux.Next(targets) do mark(tc) end
	end
	return added
end
local function detachFreeExZone(added)
	for i=1,#added do added[i]:Reset() end
end
function Era.GetLocationCountFromExFree(tp,uplayer,mg,c,zone)
	local added=attachFreeExZone(c)
	local count,list
	if zone~=nil then
		count,list=Duel.GetLocationCountFromEx(tp,uplayer,mg,c,zone)
	else
		count,list=Duel.GetLocationCountFromEx(tp,uplayer,mg,c)
	end
	detachFreeExZone(added)
	return count,list
end
function Era.SpecialSummonFromExFree(targets,sumtype,sumplayer,toplayer,nocheck,nolimit,pos,zone)
	local added=attachFreeExZone(targets)
	local res
	if zone~=nil then
		res=Duel.SpecialSummon(targets,sumtype,sumplayer,toplayer,nocheck,nolimit,pos,zone)
	else
		res=Duel.SpecialSummon(targets,sumtype,sumplayer,toplayer,nocheck,nolimit,pos)
	end
	detachFreeExZone(added)
	return res
end
function Era.SpecialSummonStepFromExFree(tc,sumtype,sumplayer,toplayer,nocheck,nolimit,pos,zone)
	local added=attachFreeExZone(tc)
	local res
	if zone~=nil then
		res=Duel.SpecialSummonStep(tc,sumtype,sumplayer,toplayer,nocheck,nolimit,pos,zone)
	else
		res=Duel.SpecialSummonStep(tc,sumtype,sumplayer,toplayer,nocheck,nolimit,pos)
	end
	detachFreeExZone(added)
	return res
end

--ERA Pendulum helper: register alternate activation from hand into S/T Zone as a Continuous Spell.
function Era.EnablePendulumAsContinuousSpell(c)
	local e=Effect.CreateEffect(c)
	e:SetDescription(ERA_DESC_ACTIVATE_CSPELL)
	e:SetType(EFFECT_TYPE_ACTIVATE)
	e:SetCode(EVENT_FREE_CHAIN)
	e:SetRange(LOCATION_HAND)
	e:SetProperty(0,EFFECT_FLAG2_PENDULUM_CSPELL)
	c:RegisterEffect(e)
end
function Era.EnablePendulumAttribute(c,reg)
	aux.EnablePendulumAttribute(c,reg)
	if reg==nil or reg then
		Era.EnablePendulumAsContinuousSpell(c)
	end
end
function Era.CanPlacePendulumInSZone(dest)
	return Duel.CheckLocation(dest,LOCATION_PZONE,0) or Duel.CheckLocation(dest,LOCATION_PZONE,1)
		or Duel.GetLocationCount(dest,LOCATION_SZONE)>0
end
function Era.PlacePendulumInSZone(tc,tp,dest,src)
	dest=dest or tp
	if not tc then return false end
	if tc:IsOriginalType(TYPE_PENDULUM) and (Duel.CheckLocation(dest,LOCATION_PZONE,0) or Duel.CheckLocation(dest,LOCATION_PZONE,1)) then
		return Duel.MoveToField(tc,tp,dest,LOCATION_PZONE,POS_FACEUP,true)
	end
	if Duel.GetLocationCount(dest,LOCATION_SZONE)<=0 then return false end
	if not Duel.MoveToField(tc,tp,dest,LOCATION_SZONE,POS_FACEUP,true) then return false end
	local e=Effect.CreateEffect(src or tc)
	e:SetCode(EFFECT_CHANGE_TYPE)
	e:SetType(EFFECT_TYPE_SINGLE)
	e:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	e:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
	e:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
	tc:RegisterEffect(e,true)
	return true
end
RESETS_STANDARD_DISABLE=RESETS_STANDARD_DISABLE or (RESETS_STANDARD+RESET_DISABLE)
if not Card.IsOriginalType then
	function Card.IsOriginalType(c,t) return bit.band(c:GetOriginalType(),t)~=0 end
end
if not Card.IsOriginalRace then
	function Card.IsOriginalRace(c,r) return bit.band(c:GetOriginalRace(),r)~=0 end
end
function Era.BASetCost(c,value)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_SINGLE)
	e:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	e:SetCode(c:IsType(TYPE_LINK) and EFFECT_CHANGE_LINK or c:IsType(TYPE_XYZ) and EFFECT_CHANGE_RANK or EFFECT_CHANGE_LEVEL)
	e:SetValue(value)
	e:SetReset(RESET_EVENT+RESETS_STANDARD)
	c:RegisterEffect(e)
end

function Era.BACost(c)
	if c:IsType(TYPE_LINK) then return c:GetLink() end
	if c:IsType(TYPE_XYZ) then return c:GetRank() end
	return c:GetLevel()
end

--Archetypes (Data/OcgCards/era_archetypes.json). The card reader assigns these from catalog tags.
SET_GOBLIN=0xac
SET_GOBLIN_RIDER=0x10ac      --counts as SET_GOBLIN (official OCG Goblin Biker setcode)
SET_SLAVE=0xe02
SET_WHITE_FOREST=0x1b1
SET_DIABELL=0x19b
SET_SINFUL_SPOILS=0x19e
SET_DOGMATIKA=0x145
SET_DOGMARRA=0x1145          --counts as SET_DOGMATIKA (official OCG 0x145)
SET_BRANDED=0x15d
SET_DESPIA=0x164
SET_BYSTIAL=0x188
SET_TRIBRIGADE=0x14d
SET_ECCLESIA=0x1d7
SET_VIRTUOUS_MAIDEN=0xe03    --烙印の聖女 (ERA archetype; Era.IsVirtuousMaiden also matches official OCG maidens)
SET_BYSTIAL_HOST=0xe04       --ビーステッドの母体 (ERA archetype)
SET_FLEURDELIS=0xe05         --フルルドリス (ERA archetype; Era.IsFleurdelis also matches official OCG Fleurdelis)
SET_QUEM=0xe06               --クエム (ERA archetype; Era.IsQuem also matches official OCG Quem)
SET_EXOSISTER=0x172          --エクソシスター (official OCG Exosister setcode)
SET_CRYSISTER=0xe07          --クライシスター (ERA archetype)
SET_CATHARSISTER=0xe08       --カタルシスター (ERA archetype)
SET_EVIL_SPIRIT=0xe09        --悪霊 (ERA archetype; no official OCG setcode exists)
SET_SISTER_ELIS=0xe0a        --Elis (OCG Exosister Elis + Crysister Elis, from card JSON tags)
SET_SISTER_STELLA=0xe0b      --Stella (OCG Exosister Stella + Crysister Stella, from card JSON tags)
SET_SISTER_SOPHIA=0xe0c      --Sophia (OCG Exosister Sophia + Crysister Sophia, from card JSON tags)
SET_SISTER_IRENE=0xe0d       --Irene (OCG Exosister Irene + Crysister Irene, from card JSON tags)
SET_SISTER_MARTHA=0xe0e      --Martha (OCG Exosister Martha + Crysister Martha, from card JSON tags)
SET_ALUBER=0xe0f             --Aluber (from card JSON tags)
SET_FIENDSMITH=0x1b0         --デモンスミス (official OCG Fiendsmith setcode)
SET_MAD_MACHINE=0xe10        --狂逝の機械 (MadMachine / WeakGear ERA archetype)
SET_MC=0xe11                 --マインド・コントロール (Mind Control ERA archetype)
SET_SKY_STRIKER=0x115        --閃刀 (official OCG Sky Striker)
SET_SKY_STRIKER_ACE=0x1115   --閃刀姫 (official OCG Sky Striker Ace, counts as 0x115)
SET_A_SKY_STRIKER=0xe12      --A閃刀 (ERA A-Sky Striker)
SET_A_SKY_STRIKER_ACE=0x1e12 --A閃刀姫 (ERA A-Sky Striker Ace, counts as 0xe12)
SET_AZALEA=0xe13             --アザレア (all 4 Azalea cards: OCG 98462037, 56741506; ERA 39710, 39715)
SET_DOT_ZIN=0xe14            --ドットジン (.zin ERA archetype)
SET_LIVE_TWIN=0x1151         --Live☆Twin (official OCG 0x1151; also AliVe♡Twin & Live☆Win)
SET_EVIL_TWIN=0x2151         --Evil★Twin (official OCG 0x2151; also Evil★Win)
SET_KISIKIL=0x152            --Ki-sikil (official OCG 0x152)
SET_LILLA=0x153              --Lil-la (official OCG 0x153)
SET_ALIVE=0xe15              --AliVe♡Twin (ERA archetype)
SET_LIVEDO=0xe16             --Live♥Do (ERA archetype)
SET_LIVE_WIN=0xe17           --Live☆Win (ERA archetype)
SET_EVIL_WIN=0xe18           --Evil★Win (ERA archetype)
SET_CENTURION=0x1a2          --センチュリオン (official OCG Centur-Ion setcode)
SET_EMBLEMA=0x1b3            --エンブレーマ (official OCG Emblema setcode)
SET_INDECENTURION=0xe19      --インディセンチュリオン (ERA Indecenturion archetype)
SET_ARTMAGE=0x1cd            --アルトメギア (official OCG Artmage setcode)
SET_POWER_PATRON=0x1ce       --獄神 (official OCG Power Patron setcode)
SET_DOOMZ=0x1d2              --ドゥームズ (official OCG DoomZ setcode)
SET_ELFNOTE=0x1d8            --エルフェンノーツ (official OCG Elfnote setcode)
SET_THEOREALIZE=0x1e0        --予幻視 (official OCG Theorealize setcode)
SET_ARS_MAGNA=0x1e6          --アルス＝マグナ (official OCG Ars Magna setcode)
SET_DIACTORUS=0x1e7          --獄徒 (official OCG Diactorus setcode)
SET_MEDIUS=0x1e8             --メディウス (official OCG Medius setcode)
SET_SEX_PATRON=0xe1a         --性獄神 (ERA Sex-Patron archetype)
SET_SEX_PATRON_DUELIST=0xe1b --性獄神の決闘者 (ERA Sex-Patron Duelist archetype: 666, 42504)
SET_ALIEN=0xc --外星 (official OCG setcode)
SET_SCRAP=0x24 --废铁 (official OCG setcode)
SET_VYLON=0x30 --大日 (official OCG setcode)
SET_WORM=0x3e --异虫 (official OCG setcode)
SET_DJINN=0x6d --魔人 (official OCG setcode)
SET_UTOPIC=0x7f --霍普 (official OCG setcode)
SET_PALEOZOIC=0xd4 --伯吉斯异兽 (official OCG setcode)
SET_SUNGOD=0x1ef --太阳神 (official OCG setcode)
SET_CXYZ=0x1073 --混沌超量 (official OCG setcode)
SET_CYBERDARK=0x4093 --电子暗黑 (official OCG setcode)
SET_AMAZONESS=0x4 --亚马逊 (official OCG setcode)
SET_ARCANAFORCE=0x5 --秘仪之力 (official OCG setcode)
SET_TG=0x27 --科技属 (official OCG setcode)
SET_LV=0x41 --LV (official OCG setcode)
SET_WINDUP=0x58 --发条 (official OCG setcode)
SET_ZEXAL=0x7e --异热同心 (official OCG setcode)
SET_GHOSTRICK=0x8d --鬼计 (official OCG setcode)
SET_CYBERNETIC=0x94 --电子科技 (official OCG setcode)
SET_PERFORMAPAL=0x9f --娱乐伙伴 (official OCG setcode)
SET_NEKROZ=0xb4 --影灵衣 (official OCG setcode)
SET_VOID=0xc5 --炼狱 (official OCG setcode)
SET_PERFORMAGE=0xc6 --娱乐法师 (official OCG setcode)
SET_ARMED_DRAGON=0x111 --武装龙 (official OCG setcode)
SET_LIGHTSWORN=0x38 --光道 (official OCG setcode)
SET_SUBTERROR=0xed --地中族 (official OCG setcode)
SET_AROMA=0xc9 --芳香 (official OCG setcode)
SET_PREDICTIONPRINCESS=0xcc --占术姬 (official OCG setcode)
SET_CIPHER=0xe5 --光波 (official OCG setcode)
SET_SILENTMAGICIAN=0xe8 --沉默魔术师 (official OCG setcode)
SET_NUMERON=0x14a --源数 (official OCG setcode)
SET_SOLFACHORD=0x162 --七音服 (official OCG setcode)
SET_SEVENTH=0x175 --七皇 (official OCG setcode)
SET_BARIANS=0x176 --异晶人的 (official OCG setcode)
SET_MIKANKO=0x18d --御巫 (official OCG setcode)
SET_VAALMONICA=0x1a3 --异响鸣 (official OCG setcode)
SET_TOY=0x1a8 --玩具 (official OCG setcode)
SET_FUSIONDRAGON=0x1046 --融合龙 (official OCG setcode)
SET_ASSAULTMODE=0x104f --/爆裂体 (official OCG setcode)
SET_HARPIELADY=0x1064 --鹰身女郎 (official OCG setcode)
SET_SPELLBOOK=0x106e --魔导书 (official OCG setcode)
SET_TRAPTRIX=0x108a --虫惑魔 (official OCG setcode)
SET_RITUALBEASTTAMER=0x10b5 --灵兽使 (official OCG setcode)
SET_ABYSSACTOR=0x10ec --魔界剧团 (official OCG setcode)
SET_PENDULUMDRAGON=0x10f2 --灵摆龙 (official OCG setcode)
SET_SUPREMEKINGGATE=0x10f8 --霸王门 (official OCG setcode)
SET_GRANSOLFACHORD=0x1162 --大钢琴之七音服 (official OCG setcode)
SET_SYNCHRODRAGON=0x2017 --同调龙 (official OCG setcode)
SET_SPIRITUALBEAST=0x20b5 --精灵兽 (official OCG setcode)
SET_ABYSSSCRIPT=0x20ec --魔界台本 (official OCG setcode)
SET_SWORDSOUL=0x16b --相剑 (official OCG setcode)
SET_MITSURUGI=0x1c3 --巳剑 (official OCG setcode)
SET_KAIJU=0xd3 --坏兽 (official OCG setcode)
SET_STEELSWARM=0x100a --侵入魔鬼 (official OCG setcode)
SET_EYESRESTRICT=0x1110 --眼纳祭神 (official OCG setcode)
SET_TEARLAMENTS=0x181        --ティアラメンツ (official OCG Tearlaments setcode)
SET_WATERKIN=0xe2d           --水眷 (ERA Waterkin umbrella archetype)
SET_JOY_SONG_WATERKIN=0x1e2d --歡歌水眷 (ERA Joy-Song Waterkin, counts as SET_WATERKIN)
SET_LEWD_SONG_WATERKIN=0x2e2d --淫歌水眷 (ERA Lewd-Song Waterkin, counts as SET_WATERKIN)
SET_WATERKIN_LEWDGEAR=0x3e2d --水眷淫装 (ERA Waterkin Lewdgear, counts as SET_WATERKIN)
SET_PINZHEN=0xe2e            --嬪鎮 / 嫔镇 (ERA Pinzhen archetype)
SET_ECM=0xe37                --エンコーメイト / 援交伴侣 (ERA EcM archetype)
SET_DUELIST=0xe38            --決闘者 / 决斗者 (ERA Duelist tag)
SET_DARK_MAGICIAN_GIRL=0x30a2
SET_MAGICIAN_GIRL=0x20a2
SET_GAGAGA=0x54
SET_ONOMAT=0x13a
TYPE_HYPERDIMENSION=0x8000000
SET_ROGUE=0xe40
SET_GRENDIOS=0x1e40
SET_SLAVELSWARM=0xe41
SET_CAPTIVELSWARM=0xe42
SET_ILLUSION_EYES=0xe43
SET_TRIP_AROMA=0xe44
SET_ILLUSIONIST=0xe45
SET_INFESTATION=0x65
SET_MILLENNIUM_OCG=0x1ae
SET_CONSTELLAR=0x53
SET_HOLSTEIN=0xe46
SET_KAIKANJU=0xe47
SET_KAIKAN_MAIDEN=0xe48
SET_WINDA=0xe49
SET_ARIEL=0xe4a
SET_EMILIA=0xe4b
SET_RABBIT=0xe4c
SET_KAIKAN_WINGS=0xe4d
SET_BEWITCHMENT=0xe4e
SET_MAPPO_U=0xe4f
SET_SPELL_COUNTER=0xe50
SET_CROWLEY=0xe51
SET_SLACKER_MAGICIAN=0xe52
SET_AKASHIC=0xe53
SET_POSEIDRA=0xe54
SET_ANCIENT_FAIRY=0xe55
SET_CRIMSON_DRAGON=0xe56
SET_PSY_FRAME_DRIVER=0xe57
SET_POT=0xe58
SET_FOUR_HEAVENLY_DRAGONS=0xe59
SET_ANTI_KAIJU=0xe5a
SET_DUEL_DRAGON=0xe5b
SET_GIZMEK=0xe5c
SET_EYES_OF_BLUE=0xe5d
SET_ATLANTIS=0xe5e
SET_LIGHT_AND_DARKNESS_RITUAL=0xe5f
SET_LEGENDARY_DRAGON=0xe60
SET_EVOL=0xe61
SET_HORUS=0x19d
SET_ROLAND=0x148
SET_DARK_MAGICIAN=0x10a2
SET_FABLED=0x35
SET_SYNCHRO=0x17
SET_XYZ=0x73
SET_CYBER_DRAGON=0x1093
SET_DDD=0x10af
SET_FORBIDDEN=0x11d
SET_ROSE_DRAGON=0x1123
SET_RITUAL_BEAST=0xb5
SET_MULCHARMY=0x1b2
SET_SABER=0xd
SET_BLACKWING=0x33
SET_SHARK=0x1b8
SET_FROG=0x12
SET_RED_DRAGON_ARCHFIEND=0x1045
SET_VISAS=0x198
SET_GAIA_THE_FIERCE_KNIGHT=0xbd
SET_MECHA_PHANTOM_BEAST=0x101b
SET_BLUE_EYES_WHITE_DRAGON=0xe62
SET_LUST_CARVING=0xe2f       --刻淫 (ERA Lust-Carving archetype)
SET_PARASITE=0xe30           --パラサイト (ERA Parasite archetype)
SET_NINJA=0x2b               --忍者 (official OCG Ninja setcode)
SET_MACHINA=0x36             --マシンナーズ (official OCG Machina setcode)
SET_VAMPIRE=0x8e             --ヴァンパイア (official OCG Vampire setcode)
SET_MALISS=0x1bf             --M∀LICE (official OCG Maliss setcode)
SET_TENTACLE=0xe31           --触手 (ERA Tentacle archetype)
SET_SLIME=0xe32              --スライム (ERA Slime archetype)
SET_ORC=0xe33                --オーク (ERA Orc archetype)
SET_ERANSOM=0xe67            --E.R.ANSOM (ERA ransomware archetype)
SET_POSSESSION=0xe68         --ポゼッション / 附身灵 (ERA Possession archetype)
COUNTER_POLLUTION=0x1e09     --汚染カウンター / 污染指示物 (99792 Corrupting Possession Ghost)
SET_SECRET_HONEY=0xe6a       --秘蜜 (ERA Secret Honey archetype)
SET_SECRET_BEE=0x1e6a        --秘蜜蜂 (ERA Secret Bee archetype, counts as SET_SECRET_HONEY)
SET_CORRUPTED_MERCENARY=0xe6c --堕落傭兵 / 堕落佣兵 (ERA Corrupted Mercenary archetype)
SET_GROPING_MAGICIAN=0xe6d   --おさわりマジシャン / 咸猪手魔术师 (ERA Groping Magician archetype)
SET_BESTIAL_LUST=0xe6e       --獣欲 / 兽欲 (ERA BestialLust archetype)
ERA_FLAG_BROODMARE=0xe0f7    --牝畜 / 牝畜 (46.獣欲 dynamic on-field category)
COUNTER_HYBRID=0x1e0a        --個別カウンター (Hybrid Counter for 59732 Hybrid Dragon Harpie)
SET_ERA_ABYSSACTOR=0xe70     --淫魔界劇団 (ERA Lewd Abyss Actor archetype)
SET_ERA_ABYSSSCRIPT=0xe71    --淫魔界台本 (ERA Lewd Abyss Script archetype)
SET_SABBATRICE=0xe72         --サバトリス / 魔宴 (ERA Sabbatrice archetype)
COUNTER_MALIGNANT=0x1e0b     --悪性カウンター / 恶性指示物 (Sabbatrice Malignant Counter)
SET_CONJURING=0xe74          --奇術 / 魔术 (ERA Conjuring archetype)
SET_SLAVE_PREDICTION_PRINCESS=0xe76 --隷占術姫 / 隶占术姬 (ERA Slave Prediction Princess archetype)
SET_SUCCUBUS_GIRL=0xe77      --サキュバス・ガール / 淫魔女孩 (ERA Succubus Girl archetype)
SET_DOREMI_IDOL=0xe78        --ドレミアイドル / 七音偶像 (ERA Solfachord Idol archetype)
ERA_FLAG_DOREMI_FAN=0xe0f9   --推し / 粉丝 (38.ドレミアイドル fan bitmask)
SET_SUCKING_STATUE=0xe79     --吸石像 / 吸石像 (ERA Sucking Statue archetype)
SET_PHALLICISM=0xe7a         --ファリシズム / 男根崇拜 (ERA Phallicism archetype)
COUNTER_FAITH=0x1e0c         --信仰カウンター / 信仰指示物 (37.ファリシズム)
ERA_FLAG_PHA_SLAVE=0xe0fa    --Phaスレイヴ (37.ファリシズム slave flag)
SET_WAKURANMA=0xe7b          --惑乱魔 / 惑乱魔 (ERA Wakuranma archetype)
SET_HONEY_HOLE=0xe7c         --蜜穴 / 蜜穴 (ERA Honey Hole archetype)
ERA_FLAG_WAKURANMA_MARK=0xe0fb --惑乱魔 蟲紋 bitmask (bits 0..14)
ERA_FLAG_WAKURANMA_BATTLE=0xe0fc --惑乱魔 Battle Phase leave-field tracker
ERA_FLAG_WAKURANMA_PRISONER=0xe0fd --99072 淫塗の蜜穴 captured prisoner marker
ERA_FLAG_ERA_CARD=0xe0fe     --dynamic E.R.A category flag (18.ドットZin 効果追加カテ=E.R.A)
SET_SYNCHRON=0x1017          --シンクロン / 同调士 (official OCG Synchron setcode)
SET_YOUGAN=0xe7d             --幼玩 / 幼玩 (39547 Yougan Maximum archetype)
SET_WOMB_PRISON=0xe7e        --胎獄 / 胎狱 (ERA Womb Prison archetype)
COUNTER_KANTAI=0x1e0d        --還胎カウンター (50.胎獄 Kantai Counter)
ERA_FLAG_WP_KANTAI=0xe0ff    --50.胎獄 Kantai state flag
ERA_FLAG_WP_AGE=0xe100       --50.胎獄 Aberration age flag
SET_HORNYTRICK=0xe7f         --ハゥニィトリック / 淫计 (ERA Hornytrick archetype)
SET_FALLEN_NEKROZ=0xe80      --堕影霊衣 / 堕影灵衣 (ERA Fallen Nekroz archetype)
SET_GROOM_RITUAL_BEAST=0xe81 --婿霊獣 / 婿灵兽 (ERA Groom Ritual Beast archetype)
-- EraWombPrison (50.胎獄) shared Kantai (Womb-Return) state & standby timer
Era.WombPrison=Era.WombPrison or {}
local WP=Era.WombPrison
local function wpState()
	if not WP._s then
		WP._s={entries={},ever={},player={},playerCompleted={[0]=0,[1]=0},completeTurn={[0]=-1,[1]=-1},timer=false}
	end
	return WP._s
end
function WP.TokenIdFromAge(age)
	if age==1 then return 159450 elseif age==2 then return 159451 elseif age==3 then return 159452 end
	return 0
end
function WP.AgeFromCode(code)
	if code==159450 then return 1 elseif code==159451 then return 2 elseif code==159452 then return 3 end
	return 0
end
function WP.Notify(cardId,trigger,tp,srcCard,targets,counters)
	local list={}
	if targets then
		if aux.GetValueType(targets)=="Card" then list={targets}
		else for tc in aux.Next(targets) do list[#list+1]=tc end end
	end
	local params={cardId,counters or 0,#list}
	for i=1,math.min(#list,12) do
		params[#params+1]=Era.OriginOwner(list[i])
		params[#params+1]=Era.OriginCode(list[i])
	end
	if srcCard then Era.NotifyCards(tp,srcCard,list) end
	Stage.Notify("duel:"..cardId..":"..trigger,tp,table.unpack(params))
end
function WP.IsValidEntry(tc,entry)
	return tc and entry and tc:IsLocation(LOCATION_REMOVED) and tc:GetFlagEffect(ERA_FLAG_WP_KANTAI)>0 and entry.remain>0
end
function WP.ActiveMonsterCounts(tp)
	local st=wpState()
	local theme,nonTheme=0,0
	for tc,entry in pairs(st.entries) do
		if entry.activator==tp and WP.IsValidEntry(tc,entry) then
			if tc:IsSetCard(SET_WOMB_PRISON) then theme=theme+1 else nonTheme=nonTheme+1 end
		end
	end
	return theme,nonTheme
end
function WP.ActiveMonsterCount(tp)
	local t,nt=WP.ActiveMonsterCounts(tp)
	return t+nt
end
function WP.IsKantaiBanished(tc)
	local st=wpState()
	return WP.IsValidEntry(tc,st.entries[tc])
end
function WP.GetReturnableGroup(tp)
	local st=wpState()
	local g=Group.CreateGroup()
	for tc,entry in pairs(st.entries) do
		if entry.activator==tp and WP.IsValidEntry(tc,entry) and Duel.GetLocationCount(entry.owner,LOCATION_MZONE)>0 then
			g:AddCard(tc)
		end
	end
	return g
end
function WP.PlayerEligible(tp)
	local code=Era.DuelistCode(tp)
	if code<=0 then return false end
	local g=EraGenderTable and EraGenderTable[code]
	return g==ERA_GENDER_FEMALE or g==ERA_GENDER_FUTANARI
end
function WP.IsPlayerEffective(tp,tc)
	local st=wpState()
	local p=st.player[tp]
	return p~=nil and p.card==tc and tc:IsLocation(LOCATION_SZONE) and tc:IsControler(tp) and tc:IsFaceup() and not tc:IsDisabled()
end
function WP.IsPlayerActive(tp)
	local st=wpState()
	local p=st.player[tp]
	return p~=nil and p.card and p.card:IsLocation(LOCATION_SZONE) and p.card:IsControler(tp)
end
function WP.IsPlayerEffectiveActive(tp)
	local st=wpState()
	local p=st.player[tp]
	return p~=nil and WP.IsPlayerEffective(tp,p.card)
end
function WP.CanHandSummon(tp)
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and (WP.ActiveMonsterCount(tp)>=1 or WP.IsPlayerEffectiveActive(tp))
end
function WP.PlayerCanStart(tp)
	return WP.PlayerEligible(tp) and not WP.IsPlayerActive(tp) and Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and not Duel.IsExistingMatchingCard(Card.IsCode,tp,LOCATION_SZONE,0,1,nil,179450)
end
function WP.EnsureTimer(c)
	local st=wpState()
	if st.timer then return end
	st.timer=true
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e:SetCode(EVENT_PHASE+PHASE_STANDBY)
	e:SetCountLimit(1)
	e:SetOperation(WP.OnStandby)
	Duel.RegisterEffect(e,0)
end
function WP.StartMonster(e,tp,tc,age,sourceCode)
	if not tc or not tc:IsFaceup() or not Era.IsFemale(tc) or age<1 or age>3 then return false end
	local st=wpState()
	local revisit=st.ever[tc] and 1 or 0
	local owner=tc:GetOwner()
	if Duel.Remove(tc,POS_FACEUP,REASON_EFFECT+REASON_TEMPORARY)==0 or not tc:IsLocation(LOCATION_REMOVED) then return false end
	st.ever[tc]=true
	tc:RegisterFlagEffect(ERA_FLAG_WP_KANTAI,RESET_EVENT+RESETS_STANDARD,0,1)
	st.entries[tc]={activator=tp,owner=owner,initial=age,remain=age,source=sourceCode,revisit=revisit}
	WP.EnsureTimer(e:GetHandler())
	local isTheme=tc:IsSetCard(SET_WOMB_PRISON) and 1 or 0
	WP.Notify(59450,"kantai_start",tp,e:GetHandler(),tc,age*100+revisit*10+isTheme)
	Duel.RaiseEvent(tc,EVENT_CUSTOM+59454,e,REASON_EFFECT,tp,owner,age)
	return true
end
function WP.StartPlayer(e,tp,age,sourceCode)
	if age<1 or age>3 or not WP.PlayerCanStart(tp) then return false end
	local token=Duel.CreateToken(tp,179450)
	if not Duel.MoveToField(token,tp,tp,LOCATION_SZONE,POS_FACEUP,true) then return false end
	token:AddCounter(COUNTER_KANTAI,age)
	local st=wpState()
	local comp=st.playerCompleted[tp] or 0
	st.player[tp]={card=token,initial=age,source=sourceCode,completed=comp,lastTickTurn=-1}
	local el=Effect.CreateEffect(token)
	el:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	el:SetCode(EVENT_LEAVE_FIELD)
	el:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	el:SetOperation(function(ev,p_ev)
		local cur=st.player[tp]
		if cur and cur.card==token then
			st.player[tp]=nil
			WP.Notify(179450,"player_cancel",tp,token,nil,0)
		end
	end)
	token:RegisterEffect(el,true)
	WP.EnsureTimer(e:GetHandler())
	local srcIdx=sourceCode==59451 and 1 or (sourceCode==99452 and 2 or 3)
	local compBand=comp>=2 and 2 or comp
	WP.Notify(179450,"player_start",tp,token,nil,srcIdx*100+compBand*10+age)
	return true
end
function WP.EmergencyReturn(e,tp,tc)
	local st=wpState()
	local entry=st.entries[tc]
	if not WP.IsValidEntry(tc,entry) or Duel.GetLocationCount(entry.owner,LOCATION_MZONE)<=0 then return false end
	st.entries[tc]=nil
	tc:ResetFlagEffect(ERA_FLAG_WP_KANTAI)
	if Duel.SpecialSummon(tc,0,tp,entry.owner,false,false,POS_FACEUP)==0 then return false end
	st.ever[tc]=true
	local isTheme=tc:IsSetCard(SET_WOMB_PRISON) and 1 or 0
	WP.Notify(59450,"kantai_emergency",entry.owner,e:GetHandler(),tc,isTheme)
	return true
end
function WP.Hasten(tp)
	local st=wpState()
	for tc,entry in pairs(st.entries) do
		if entry.activator==tp and WP.IsValidEntry(tc,entry) and entry.remain>=2 then
			entry.remain=entry.remain-1
		end
	end
	local p=st.player[tp]
	if p and p.card and p.card:IsLocation(LOCATION_SZONE) and p.card:IsControler(tp) and p.card:IsFaceup() then
		if p.card:GetCounter(COUNTER_KANTAI)>=2 then
			p.card:RemoveCounter(tp,COUNTER_KANTAI,1,REASON_EFFECT)
		end
	end
end
function WP.ApplyEscapeExLock(e,tp)
	local e1=Effect.CreateEffect(e:GetHandler())
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e1:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
	e1:SetTargetRange(1,0)
	e1:SetTarget(function(ef,c) return c:IsLocation(LOCATION_EXTRA) and not c:IsSetCard(SET_WOMB_PRISON) end)
	e1:SetReset(RESET_PHASE+PHASE_END+RESET_SELF_TURN,Duel.GetTurnPlayer()==tp and 2 or 1)
	Duel.RegisterEffect(e1,tp)
end
function WP.OnStandby(e,tp,eg,ep,ev,re,r,rp)
	local turnP=Duel.GetTurnPlayer()
	local st=wpState()
	local pending={}
	for tc,entry in pairs(st.entries) do
		if entry.activator==turnP then pending[#pending+1]={tc=tc,entry=entry} end
	end
	for _,item in ipairs(pending) do
		local tc,entry=item.tc,item.entry
		if not WP.IsValidEntry(tc,entry) then
			st.entries[tc]=nil
			WP.Notify(59450,"kantai_cancel",entry.owner,e:GetHandler(),tc,0)
		else
			entry.remain=entry.remain-1
			local isTheme=tc:IsSetCard(SET_WOMB_PRISON) and 1 or 0
			if entry.remain>0 then
				WP.Notify(59450,"kantai_tick",entry.owner,e:GetHandler(),tc,entry.remain*10+isTheme)
			else
				st.entries[tc]=nil
				tc:ResetFlagEffect(ERA_FLAG_WP_KANTAI)
				if Duel.GetLocationCount(entry.owner,LOCATION_MZONE)<=0 then
					WP.Notify(59450,"kantai_fail",entry.owner,e:GetHandler(),tc,entry.initial*10+isTheme)
				else
					if Duel.SpecialSummon(tc,0,entry.owner,entry.owner,false,false,POS_FACEUP_ATTACK)>0 then
						st.ever[tc]=true
						local firstFlag=0
						local curTurn=Duel.GetTurnCount()
						if st.completeTurn[entry.owner]~=curTurn then
							st.completeTurn[entry.owner]=curTurn
							firstFlag=0x10
						end
						WP.Notify(59450,"kantai_complete",entry.owner,e:GetHandler(),tc,isTheme)
						if Era.IsFemale(tc) and Duel.GetLocationCount(entry.activator,LOCATION_MZONE)>0 then
							local tkId=WP.TokenIdFromAge(entry.initial)
							if tkId>0 then
								local tk=Duel.CreateToken(entry.activator,tkId)
								Duel.SpecialSummon(tk,0,entry.activator,entry.activator,false,false,POS_FACEUP_ATTACK)
								WP.Notify(59450,"kantai_birth",entry.activator,e:GetHandler(),tc,entry.initial*10+isTheme)
							end
						end
						Duel.RaiseSingleEvent(tc,EVENT_CUSTOM+59451,e,REASON_EFFECT,entry.activator,entry.owner,entry.initial)
						Duel.RaiseEvent(tc,EVENT_CUSTOM+59450,e,REASON_EFFECT,entry.activator,entry.owner,entry.initial+firstFlag)
					end
				end
			end
		end
	end
	-- Player Guest tick
	local p=st.player[turnP]
	if p and p.card and p.lastTickTurn~=Duel.GetTurnCount() and WP.IsPlayerEffective(turnP,p.card) then
		p.lastTickTurn=Duel.GetTurnCount()
		local ct=p.card:GetCounter(COUNTER_KANTAI)
		if ct>0 then
			p.card:RemoveCounter(turnP,COUNTER_KANTAI,1,REASON_EFFECT)
			Duel.Damage(turnP,1000,REASON_EFFECT)
			ct=p.card:GetCounter(COUNTER_KANTAI)
		end
		if Duel.GetLP(turnP)<=0 or not WP.IsPlayerEffective(turnP,p.card) then return end
		local compBand=p.completed>=2 and 2 or p.completed
		WP.Notify(179450,"player_tick",turnP,p.card,nil,compBand*10+ct)
		if ct<=0 then
			local pcard=p.card
			local initAge=p.initial
			st.playerCompleted[turnP]=(st.playerCompleted[turnP] or 0)+1
			st.player[turnP]=nil
			Duel.SendtoGrave(pcard,REASON_RULE)
			local finBand=st.playerCompleted[turnP]>=3 and 3 or st.playerCompleted[turnP]
			WP.Notify(179450,"player_complete",turnP,pcard,nil,finBand)
			if Duel.GetLocationCount(turnP,LOCATION_MZONE)>0 then
				local tkId=WP.TokenIdFromAge(initAge)
				if tkId>0 then
					local tk=Duel.CreateToken(turnP,tkId)
					Duel.SpecialSummon(tk,0,turnP,turnP,false,false,POS_FACEUP_ATTACK)
					WP.Notify(179450,"player_birth",turnP,pcard,nil,initAge)
				end
			end
			if Duel.IsPlayerCanDraw(turnP,1) then Duel.Draw(turnP,1,REASON_EFFECT) end
		end
	end
end
-- EraYou (80.あなたのカテゴリ) shared Magical Dick / giant penis check
function Era.HasMagicalPenis(tp) return (EraDuelistAttack and (EraDuelistAttack[tp] or 0)>=2500) or Duel.IsExistingMatchingCard(function(tc) return tc:IsFaceup() and tc:IsCode(79882) end,tp,LOCATION_ONFIELD,0,1,nil) end
-- Climax Magic (43.絶頂魔導) shared Pendulum, S/T placement, Power Source, and Spell/Trap copy helpers
Era.ClimaxMagic=Era.ClimaxMagic or {}
Era.ClimaxMagic.GENERIC_ERA_ST={79549,79600,79601,79602,79603,79604,79605,79606,79609,79611,79612,79613,79614,79615,79616,79618,79619,79620,79621,79622,79623,79624,79630,79631,79637,79650,79667,79668,79669,79670,79672,79673,99600,99601,99602,99603,99604,99605,99606,99607,99608,99620}
function Era.ClimaxMagic.OwnerHasPenis(tp) local g=EraGenderTable and EraGenderTable[Era.DuelistCode(tp)] return g==ERA_GENDER_MALE or g==ERA_GENDER_FUTANARI end
function Era.ClimaxMagic.HasLab(tp) return Duel.IsExistingMatchingCard(function(c) return c:IsFaceup() and c:IsCode(79810) end,tp,LOCATION_ONFIELD,0,1,nil) end
function Era.ClimaxMagic.IsEraSTFromHand(re) if not re then return false end local tc=re:GetHandler() return re:IsHasType(EFFECT_TYPE_ACTIVATE) and tc:IsStatus(STATUS_ACT_FROM_HAND) and re:IsActiveType(TYPE_SPELL+TYPE_TRAP) and tc:GetOriginalType()&TYPE_PENDULUM==0 and Era.IsEraCard(tc) end
function Era.ClimaxMagic.PlaceInSZone(tc,tp,dest) dest=dest or tp if not tc then return false end if tc:IsLocation(LOCATION_SZONE) and not tc:IsLocation(LOCATION_FZONE) and tc:GetControler()==dest then if tc:IsFacedown() and Duel.ChangePosition(tc,POS_FACEUP)==0 then return false end else if Duel.GetLocationCount(dest,LOCATION_SZONE)<=0 then return false end if not Duel.MoveToField(tc,tp,dest,LOCATION_SZONE,POS_FACEUP,true) then return false end end if not tc:IsLocation(LOCATION_PZONE) then local e=Effect.CreateEffect(tc) e:SetType(EFFECT_TYPE_SINGLE) e:SetProperty(EFFECT_FLAG_CANNOT_DISABLE) e:SetCode(EFFECT_CHANGE_TYPE) e:SetValue(TYPE_SPELL+TYPE_CONTINUOUS) e:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET) tc:RegisterEffect(e,true) end return true end
function Era.ClimaxMagic.ConvertToPowerSource(tc,tp) local code,owner=Era.OriginCode(tc),Era.OriginOwner(tc) if tc:IsLocation(LOCATION_SZONE) and not tc:IsLocation(LOCATION_PZONE) and not tc:IsLocation(LOCATION_FZONE) and tc:GetControler()==1-tp then if tc:IsFacedown() and Duel.ChangePosition(tc,POS_FACEUP)==0 then return false end else if Duel.GetLocationCount(1-tp,LOCATION_SZONE)<=0 then return false end if not Duel.MoveToField(tc,tp,1-tp,LOCATION_SZONE,POS_FACEUP,true) then return false end end local reset=RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET tc:ReplaceEffect(179813,reset) local name=Effect.CreateEffect(tc) name:SetType(EFFECT_TYPE_SINGLE) name:SetProperty(EFFECT_FLAG_CANNOT_DISABLE) name:SetCode(EFFECT_CHANGE_CODE) name:SetValue(179813) name:SetReset(reset) tc:RegisterEffect(name,true) local kind=name:Clone() kind:SetCode(EFFECT_CHANGE_TYPE) kind:SetValue(TYPE_SPELL+TYPE_CONTINUOUS) tc:RegisterEffect(kind,true) local setc=name:Clone() setc:SetCode(EFFECT_ADD_SETCODE) setc:SetValue(SET_CLIMAX_MAGIC) tc:RegisterEffect(setc,true) local touch=Effect.CreateEffect(tc) touch:SetType(EFFECT_TYPE_SINGLE) touch:SetProperty(EFFECT_FLAG_CANNOT_DISABLE) touch:SetRange(LOCATION_SZONE) touch:SetReset(reset) Era.ContinuousTouch(tc,touch) if Era.OriginCode(tc)~=code or Era.OriginOwner(tc)~=owner then Era.SetOrigin(tc,code,owner,reset) end return true end
function Era.ClimaxMagic.IsCopyableST(tc,climaxOnly) local t=tc:GetType() local ok=(t==TYPE_SPELL) or (t==TYPE_SPELL+TYPE_QUICKPLAY) or (t==TYPE_TRAP) if not ok then return false end if climaxOnly then return tc:IsSetCard(SET_CLIMAX_MAGIC) end return Era.IsEraCard(tc) end
function Era.ClimaxMagic.ApplySTEffect(tc,e,tp,eg,ep,ev,re,r,rp) if not tc then return end local te,ceg,cep,cev,cre,cr,crp=tc:CheckActivateEffect(true,true,true) if not te then te=tc:GetActivateEffect() end if not te then return end local op=te:GetOperation() if not op then return end if te:IsHasProperty(EFFECT_FLAG_CARD_TARGET) then local tg=te:GetTarget() if tg then if not tg(e,tp,ceg or eg,cep or ep,cev or ev,cre or re,cr or r,crp or rp,0) then return end tg(e,tp,ceg or eg,cep or ep,cev or ev,cre or re,cr or r,crp or rp,1) end end op(e,tp,ceg or eg,cep or ep,cev or ev,cre or re,cr or r,crp or rp) Duel.ClearTargetCard() end
function Era.ClimaxMagic.RegisterPendulumBase(c,id,withSearch) Era.EnablePendulumAttribute(c) c:EnableCounterPermit(0x1,LOCATION_SZONE) local e1=Effect.CreateEffect(c) e1:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS) e1:SetCode(EVENT_CHAIN_SOLVED) e1:SetRange(LOCATION_SZONE) e1:SetCondition(function(e,tp,eg,ep,ev,re) return e:GetHandler():IsFaceup() and Era.ClimaxMagic.IsEraSTFromHand(re) end) e1:SetOperation(function(e,tp) local h=e:GetHandler() if h:AddCounter(0x1,1) then Era.Trigger(h,"lust_mark",h,h:GetCounter(0x1),nil,tp) end end) c:RegisterEffect(e1) if withSearch then local e2=Effect.CreateEffect(c) e2:SetDescription(aux.Stringid(id,0)) e2:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH) e2:SetType(EFFECT_TYPE_IGNITION) e2:SetRange(LOCATION_SZONE) e2:SetCountLimit(1,id) e2:SetCondition(function(e) return e:GetHandler():IsFaceup() end) e2:SetCost(function(e,tp,eg,ep,ev,re,r,rp,chk) if chk==0 then return Duel.CheckLPCost(tp,800) end Duel.PayLPCost(tp,800) end) local function sfilter(tc,tp) return tc:IsSetCard(SET_CLIMAX_MAGIC) and tc:IsAbleToHand() and not Duel.IsExistingMatchingCard(function(fc) return fc:IsFaceup() and fc:IsCode(tc:GetCode()) end,tp,LOCATION_ONFIELD,0,1,nil) end e2:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk) if chk==0 then return Duel.IsExistingMatchingCard(sfilter,tp,LOCATION_DECK,0,1,nil,tp) end Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK) end) e2:SetOperation(function(e,tp) Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND) local g=Duel.SelectMatchingCard(tp,sfilter,tp,LOCATION_DECK,0,1,1,nil,tp) if #g>0 and Duel.SendtoHand(g,nil,REASON_EFFECT)>0 then Duel.ConfirmCards(1-tp,g) local lock=Effect.CreateEffect(e:GetHandler()) lock:SetType(EFFECT_TYPE_FIELD) lock:SetProperty(EFFECT_FLAG_PLAYER_TARGET) lock:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON) lock:SetTargetRange(1,0) lock:SetTarget(function(_,sc) return not sc:IsRace(RACE_SPELLCASTER) end) lock:SetReset(RESET_PHASE+PHASE_END) Duel.RegisterEffect(lock,tp) end end) c:RegisterEffect(e2) end end
function Era.ClimaxMagic.RegisterAltFusion(c,id,hoptOffset,mat1fn,mat2fn) local e=Effect.CreateEffect(c) e:SetDescription(aux.Stringid(id,3)) e:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_FUSION_SUMMON) e:SetType(EFFECT_TYPE_IGNITION) e:SetRange(LOCATION_EXTRA) e:SetCountLimit(1,id+hoptOffset) local function costfilter(tc) return Era.IsEraCard(tc) and tc:IsType(TYPE_SPELL+TYPE_TRAP) and tc:IsDiscardable() end local function mfilter(tc) return tc:IsFaceup() and tc:IsOriginalType(TYPE_MONSTER) and tc:IsReleasable() end local function checkpair(g,tp,sc) return #g==2 and g:IsExists(function(a) return mat1fn(a) and g:IsExists(mat2fn,1,a) end,1,nil) and Duel.GetLocationCountFromEx(tp,tp,g,sc)>0 end e:SetCost(function(e,tp,eg,ep,ev,re,r,rp,chk) local mg=Duel.GetMatchingGroup(mfilter,tp,LOCATION_ONFIELD,0,nil) if chk==0 then return Duel.IsExistingMatchingCard(costfilter,tp,LOCATION_HAND,0,1,nil) and mg:CheckSubGroup(checkpair,2,2,tp,e:GetHandler()) end Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DISCARD) local dg=Duel.SelectMatchingCard(tp,costfilter,tp,LOCATION_HAND,0,1,1,nil) Duel.SendtoGrave(dg,REASON_COST+REASON_DISCARD) Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RELEASE) local sg=mg:SelectSubGroup(tp,checkpair,false,2,2,tp,e:GetHandler()) e:GetHandler():SetMaterial(sg) Duel.Release(sg,REASON_COST+REASON_FUSION+REASON_MATERIAL) end) e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk) if chk==0 then return e:GetHandler():IsCanBeSpecialSummoned(e,SUMMON_TYPE_FUSION,tp,false,false) end Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,e:GetHandler(),1,tp,LOCATION_EXTRA) end) e:SetOperation(function(e,tp) local sc=e:GetHandler() if sc:IsRelateToEffect(e) and Duel.SpecialSummon(sc,SUMMON_TYPE_FUSION,tp,tp,false,false,POS_FACEUP)>0 then sc:CompleteProcedure() end end) c:RegisterEffect(e) end
function Era.GrantEra(tc,reset) if tc then tc:RegisterFlagEffect(ERA_FLAG_ERA_CARD,reset or (RESET_EVENT+RESETS_STANDARD),0,1) end end -- also check ERA_FLAG_ERA_CARD in Era.IsEraCard(c)
function Era.DotZinAct(c,bc) if not c or not bc then return end local tp=c:GetControler() local trig,src if bc:IsSetCard(SET_TENTACLE) then trig,src="zin_act_tentacle",c elseif bc:IsSetCard(SET_SLIME) then trig,src="zin_act_slime",c elseif bc:IsSetCard(SET_GOBLIN) then trig,src="zin_act_goblin",c else local g=Era.Gender(bc) if g==ERA_GENDER_FEMALE then trig,src="zin_act_female",bc elseif g==ERA_GENDER_MALE then trig,src="zin_act_male",bc elseif g==ERA_GENDER_FUTANARI then trig,src="zin_act_futanari",bc else trig,src="zin_act_other",bc end end Era.NotifyCards(tp,src,{c}) Stage.Notify("duel:39820:"..trig,tp,Era.OriginCode(src),0,1,Era.OriginOwner(c),Era.OriginCode(c)) end
-- Wakuranma (41.惑乱魔) shared Insect Mark, Meat Armor, Lower Attack & Battle Tracker helpers
Era.Wakuranma={}
Era.Wakuranma.BIT={
	[40070]=0,[40071]=1,[40072]=2,[40073]=3,[40074]=4,[40081]=5,[40082]=6,[40083]=7,
	[40084]=8,[40075]=9,[40076]=10,[40077]=11,[40078]=12,[40079]=13,[40080]=14
}
function Era.Wakuranma.GetMask(tc)
	if not tc or tc:GetFlagEffect(ERA_FLAG_WAKURANMA_MARK)==0 then return 0 end
	return tc:GetFlagEffectLabel(ERA_FLAG_WAKURANMA_MARK) or 0
end
function Era.Wakuranma.HasBit(tc,b)
	return bit.band(Era.Wakuranma.GetMask(tc),bit.lshift(1,b))~=0
end
function Era.Wakuranma.Count(tc)
	local mask=Era.Wakuranma.GetMask(tc)
	if mask==0 then return 0 end
	local cnt=0
	for b=0,14 do
		if bit.band(mask,bit.lshift(1,b))~=0 then cnt=cnt+1 end
	end
	return cnt
end
function Era.Wakuranma.HasAny(tc)
	return Era.Wakuranma.GetMask(tc)~=0
end
function Era.Wakuranma.Has4Marks(tc)
	return tc:IsFaceup() and Era.Wakuranma.Count(tc)>=4
end
function Era.Wakuranma.AddBit(tc,b)
	if not tc or not tc:IsFaceup() or not tc:IsLocation(LOCATION_MZONE) then return false end
	local mask=Era.Wakuranma.GetMask(tc)
	local bv=bit.lshift(1,b)
	local had=bit.band(mask,bv)~=0
	mask=bit.bor(mask,bv)
	if tc:GetFlagEffect(ERA_FLAG_WAKURANMA_MARK)==0 then
		tc:RegisterFlagEffect(ERA_FLAG_WAKURANMA_MARK,RESET_EVENT+RESETS_STANDARD,EFFECT_FLAG_CANNOT_DISABLE,1,mask)
	else
		tc:SetFlagEffectLabel(ERA_FLAG_WAKURANMA_MARK,mask)
	end
	return had
end
function Era.Wakuranma.AddFromCard(tc,src)
	local code=type(src)=="number" and src or (src and src:GetOriginalCode() or 0)
	local b=Era.Wakuranma.BIT[code]
	if b~=nil then return Era.Wakuranma.AddBit(tc,b) end
	return false
end
function Era.Wakuranma.AddRandom(tc,count)
	if not tc or not tc:IsFaceup() or not tc:IsLocation(LOCATION_MZONE) or count<=0 then return 0 end
	local mask=Era.Wakuranma.GetMask(tc)
	local avail={}
	for b=0,14 do
		if bit.band(mask,bit.lshift(1,b))==0 then avail[#avail+1]=b end
	end
	local added=0
	for i=1,math.min(count,#avail) do
		local idx=math.random(1,#avail)
		local b=table.remove(avail,idx)
		Era.Wakuranma.AddBit(tc,b)
		added=added+1
	end
	return added
end
function Era.Wakuranma.IsHoleTrap(c)
	return c:IsType(TYPE_TRAP) and not c:IsType(TYPE_CONTINUOUS+TYPE_COUNTER)
		and (c:IsSetCard(0x4c) or c:IsSetCard(SET_HONEY_HOLE))
end
function Era.Wakuranma.EquipMeatArmor(c,target,opp)
	if not c or not target or not target:IsFaceup() or not target:IsLocation(LOCATION_MZONE) then return false end
	if Duel.GetLocationCount(opp,LOCATION_SZONE)<=0 then return false end
	local atk=math.max(0,c:GetAttack())
	if not Duel.Equip(opp,c,target,true) then return false end
	local e1=Effect.CreateEffect(target)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetCode(EFFECT_EQUIP_LIMIT)
	e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	e1:SetReset(RESET_EVENT+RESETS_STANDARD)
	e1:SetValue(function(e,tc) return tc==target end)
	c:RegisterEffect(e1)
	if atk>0 then
		local e2=Effect.CreateEffect(c)
		e2:SetType(EFFECT_TYPE_EQUIP)
		e2:SetCode(EFFECT_UPDATE_ATTACK)
		e2:SetValue(atk)
		e2:SetReset(RESET_EVENT+RESETS_STANDARD)
		c:RegisterEffect(e2)
	end
	return true
end
function Era.Wakuranma.RegisterLowerAttack(c,id,bitIdx,extraFn)
	local e=Effect.CreateEffect(c)
	e:SetDescription(aux.Stringid(id,2))
	e:SetCategory(CATEGORY_POSITION+CATEGORY_EQUIP)
	e:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e:SetCode(EVENT_BE_BATTLE_TARGET)
	e:SetCondition(function(e,tp)
		local hc=e:GetHandler()
		local a=Duel.GetAttacker()
		return hc:IsAttackPos() and a and a:IsControler(1-tp) and Duel.GetAttackTarget()==hc
	end)
	e:SetOperation(function(e,tp)
		local hc=e:GetHandler()
		local a=Duel.GetAttacker()
		if not a or not a:IsRelateToBattle() or not a:IsFaceup() then return end
		local def=math.max(0,hc:GetDefense())
		local aAtk=a:GetAttack()
		local opp=1-tp
		local extra=extraFn and extraFn(hc,tp) or 0
		if Era.HasPenis(a) and aAtk>def then
			local eq=Duel.GetLocationCount(opp,LOCATION_SZONE)>0 and 1 or 0
			Era.Trigger(hc,"conquered",hc,eq,a,tp)
			Era.Wakuranma.EquipMeatArmor(hc,a,opp)
		elseif Era.Gender(a)==ERA_GENDER_FEMALE then
			Era.Trigger(hc,"trap_f",a,extra,hc,tp)
		elseif Era.HasPenis(a) then
			Era.Trigger(hc,"trap_m",a,extra,hc,tp)
		end
		if hc:IsRelateToEffect(e) and hc:IsLocation(LOCATION_MZONE) and hc:IsAttackPos() then
			Duel.ChangePosition(hc,POS_FACEUP_DEFENSE)
		end
		Era.Wakuranma.AddBit(a,bitIdx)
	end)
	c:RegisterEffect(e)
end
function Era.Wakuranma.RegisterBattleTracker()
	if Era.Wakuranma._bt then return end
	Era.Wakuranma._bt=true
	local ge1=Effect.GlobalEffect()
	ge1:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	ge1:SetCode(EVENT_ATTACK_ANNOUNCE)
	ge1:SetOperation(function()
		Duel.ResetFlagEffect(0,ERA_FLAG_WAKURANMA_BATTLE)
		Duel.ResetFlagEffect(1,ERA_FLAG_WAKURANMA_BATTLE)
	end)
	Duel.RegisterEffect(ge1,0)
	local ge2=Effect.GlobalEffect()
	ge2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	ge2:SetCode(EVENT_LEAVE_FIELD)
	ge2:SetOperation(function(e,tp,eg)
		local ph=Duel.GetCurrentPhase()
		if ph<PHASE_BATTLE_START or ph>PHASE_BATTLE then return end
		for tc in aux.Next(eg) do
			if tc:IsPreviousLocation(LOCATION_MZONE) and tc:IsPreviousSetCard(SET_WAKURANMA) then
				Duel.RegisterFlagEffect(tc:GetPreviousControler(),ERA_FLAG_WAKURANMA_BATTLE,RESET_PHASE+PHASE_DAMAGE,0,1)
			end
		end
	end)
	Duel.RegisterEffect(ge2,0)
end
function Era.Wakuranma.LeftFieldThisBattle(tp)
	return Duel.GetFlagEffect(tp,ERA_FLAG_WAKURANMA_BATTLE)>0
end
-- Solfachord Idol (38.ドレミアイドル) shared Fan / Business / FansAttack helpers
Era.Doremi={}
Era.Doremi.IDOL_BITS={[39830]=0x001,[39831]=0x002,[39832]=0x004,[39833]=0x008,[39834]=0x010,[39835]=0x020,[39836]=0x040,[59884]=0x080,[59885]=0x100,[59886]=0x200}
Era.Doremi.BOX_BIT=0x400
function Era.Doremi.GetFanMask(tc)
	if not tc or not tc:IsFaceup() then return 0 end
	return tc:GetFlagEffectLabel(ERA_FLAG_DOREMI_FAN) or 0
end
function Era.Doremi.IsAnyFan(tc) return Era.Doremi.GetFanMask(tc)~=0 end
function Era.Doremi.IsBoxFan(tc) return bit.band(Era.Doremi.GetFanMask(tc),Era.Doremi.BOX_BIT)~=0 end
function Era.Doremi.IsFanOf(tc,idolCode)
	local b=Era.Doremi.IDOL_BITS[idolCode]
	if not b then return false end
	return bit.band(Era.Doremi.GetFanMask(tc),bit.bor(b,Era.Doremi.BOX_BIT))~=0
end
function Era.Doremi.EnsureNegateEmblem(c,tp)
	if Duel.GetFlagEffect(tp,79860)>0 then return end
	Duel.RegisterFlagEffect(tp,79860,0,0,1)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_FIELD)
	e:SetCode(EFFECT_DISABLE)
	e:SetTargetRange(0,LOCATION_MZONE)
	e:SetTarget(function(_,tc)
		local mask=Era.Doremi.GetFanMask(tc)
		if mask==0 then return false end
		if bit.band(mask,Era.Doremi.BOX_BIT)~=0 and Duel.IsExistingMatchingCard(function(mc)
			return mc:IsFaceup() and mc:IsSetCard(SET_DOREMI_IDOL) and mc:IsOriginalType(TYPE_MONSTER)
		end,tp,LOCATION_ONFIELD,0,1,nil) then return true end
		for code,b in pairs(Era.Doremi.IDOL_BITS) do
			if bit.band(mask,b)~=0 and Duel.IsExistingMatchingCard(function(mc)
				return mc:IsFaceup() and mc:IsCode(code)
			end,tp,LOCATION_ONFIELD,0,1,nil) then return true end
		end
		return false
	end)
	Duel.RegisterEffect(e,tp)
end
function Era.Doremi.AddFan(c,tp,tc,idolCode)
	Era.Doremi.EnsureNegateEmblem(c,tp)
	local b=Era.Doremi.IDOL_BITS[idolCode]
	if not b or not tc or not tc:IsFaceup() then return 0 end
	local mask=Era.Doremi.GetFanMask(tc)
	local stage,newMask=0,mask
	if mask==0 then
		newMask=b; stage=0
	elseif bit.band(mask,b)~=0 or bit.band(mask,Era.Doremi.BOX_BIT)~=0 then
		stage=1
	else
		local ct,m=0,bit.band(mask,0x3ff)
		while m>0 do ct=ct+bit.band(m,1); m=bit.rshift(m,1) end
		if ct>=2 then newMask=bit.bor(mask,Era.Doremi.BOX_BIT); stage=2
		else newMask=bit.bor(mask,b); stage=0 end
	end
	if newMask~=mask then
		-- Changing the label alone sends no client hint. Replace it so the old
		-- description is removed first. OcgCardHints.FanStatusKeys reads the mask.
		if mask~=0 then tc:ResetFlagEffect(ERA_FLAG_DOREMI_FAN) end
		tc:RegisterFlagEffect(ERA_FLAG_DOREMI_FAN,RESET_EVENT+RESETS_STANDARD,EFFECT_FLAG_CLIENT_HINT,1,newMask,0xe0f90000+newMask)
	end
	if stage==1 then
		local opp=1-tp
		local hg=Duel.GetFieldGroup(opp,LOCATION_HAND,0)
		if #hg>0 and Duel.GetRandomNumber(0,6)<#hg then
			Duel.SendtoGrave(hg:RandomSelect(opp,1),REASON_EFFECT)
			Duel.Recover(tp,700,REASON_EFFECT)
		else
			Duel.Damage(opp,700,REASON_EFFECT)
			Duel.Recover(tp,700,REASON_EFFECT)
		end
	end
	return stage
end
function Era.Doremi.Business(c,tp,idolCode)
	Era.Trigger(c,"business",nil,0,c,tp)
	if idolCode~=59884 and idolCode~=59885 and idolCode~=59886 then
		local g=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and Era.Doremi.IsFanOf(tc,idolCode) end,tp,0,LOCATION_MZONE,nil)
		if #g>=2 then
			local ct=Duel.SendtoGrave(g,REASON_RULE)
			if ct>0 then Duel.Damage(tp,ct*700,REASON_EFFECT) end
		end
	end
end
function Era.Doremi.RegisterPendulumEffect(c,id,isLow)
	Era.EnablePendulumAttribute(c)
	local e=Effect.CreateEffect(c)
	e:SetDescription(aux.Stringid(id,0))
	e:SetCategory(CATEGORY_TOEXTRA+CATEGORY_TOHAND+CATEGORY_SEARCH)
	e:SetType(EFFECT_TYPE_IGNITION)
	e:SetRange(LOCATION_SZONE)
	e:SetCountLimit(1,id+100000)
	e:SetCondition(function(e) return e:GetHandler():IsFaceup() end)
	local function filter(tc)
		if isLow then return tc:IsSetCard(SET_SOLFACHORD) and tc:IsType(TYPE_SPELL+TYPE_TRAP) and tc:IsAbleToHand() end
		return tc:IsSetCard(SET_DOREMI_IDOL) and tc:IsType(TYPE_PENDULUM) and tc:IsLevelBelow(3) and tc:IsAbleToHand()
	end
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(filter,tp,LOCATION_DECK,0,1,nil) end
		Duel.SetOperationInfo(0,CATEGORY_TOEXTRA,e:GetHandler(),1,tp,LOCATION_SZONE)
		Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
	end)
	e:SetOperation(function(e,tp)
		local tc=e:GetHandler()
		if not tc:IsRelateToEffect(e) or Duel.SendtoExtraP(tc,tp,REASON_EFFECT)==0 then return end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local g=Duel.SelectMatchingCard(tp,filter,tp,LOCATION_DECK,0,1,1,nil)
		if #g>0 then Duel.SendtoHand(g,nil,REASON_EFFECT); Duel.ConfirmCards(1-tp,g) end
		if isLow then
			local lock=Effect.CreateEffect(tc)
			lock:SetType(EFFECT_TYPE_FIELD)
			lock:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
			lock:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
			lock:SetTargetRange(1,0)
			lock:SetTarget(function(_,mc) return not mc:IsRace(RACE_FAIRY) end)
			lock:SetReset(RESET_PHASE+PHASE_END)
			Duel.RegisterEffect(lock,tp)
		end
		Era.Doremi.Business(tc,tp,id)
	end)
	c:RegisterEffect(e)
end
function Era.Doremi.RegisterFansAttack(c,id)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e:SetCode(EVENT_PHASE+PHASE_END)
	e:SetRange(LOCATION_MZONE)
	e:SetCountLimit(1)
	e:SetCondition(function(e,tp)
		return Duel.GetFieldGroupCount(tp,LOCATION_MZONE,0)==1
			and Duel.GetFieldGroupCount(tp,0,LOCATION_MZONE)==1
			and Duel.IsExistingMatchingCard(function(tc) return tc:IsFaceup() and Era.Doremi.IsFanOf(tc,id) end,tp,0,LOCATION_MZONE,1,nil)
	end)
	e:SetOperation(function(e,tp)
		local tc=e:GetHandler()
		if not tc:IsRelateToEffect(e) or not tc:IsFaceup() then return end
		Era.Trigger(tc,"fans_attack",nil,0,tc,tp)
		Era.SetAroused(tc,tc,RESET_EVENT+RESETS_STANDARD)
		Era.GrantTouch(tc,false)
	end)
	c:RegisterEffect(e)
end
function Era.Doremi.ExCandidates(tp)
	local mg=Duel.GetMatchingGroup(function(mc) return mc:IsFaceup() and mc:IsSetCard(SET_DOREMI_IDOL) end,tp,LOCATION_MZONE,0,nil)
	local res=Group.CreateGroup()
	if #mg==0 then return res end
	local exg=Duel.GetFieldGroup(tp,LOCATION_EXTRA,0)
	for sc in aux.Next(exg) do
		if sc:IsType(TYPE_SYNCHRO+TYPE_LINK) then
			for mc in aux.Next(mg) do
				if (sc:IsType(TYPE_SYNCHRO) and sc:IsSynchroSummonable(mc)) or (sc:IsType(TYPE_LINK) and sc:IsLinkSummonable(nil,mc)) then
					res:AddCard(sc); break
				end
			end
		end
	end
	return res
end
function Era.Doremi.CanExSummon(tp) return #Era.Doremi.ExCandidates(tp)>0 end
function Era.Doremi.DoExSummon(tp)
	local exg=Era.Doremi.ExCandidates(tp)
	if #exg==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local sc=exg:Select(tp,1,1,nil):GetFirst()
	if not sc then return end
	local mg=Duel.GetMatchingGroup(function(mc) return mc:IsFaceup() and mc:IsSetCard(SET_DOREMI_IDOL) end,tp,LOCATION_MZONE,0,nil)
	for mc in aux.Next(mg) do
		if sc:IsType(TYPE_SYNCHRO) and sc:IsSynchroSummonable(mc) then Duel.SynchroSummon(tp,sc,mc); return end
		if sc:IsType(TYPE_LINK) and sc:IsLinkSummonable(nil,mc) then Duel.LinkSummon(tp,sc,nil,mc); return end
	end
end
-- MIA main-deck Machines share the same summon triggers and two-card recovery.
Era.MIA={}
local mia=Era.MIA
function mia.darkMachine(c)
	return c:IsType(TYPE_MONSTER) and c:IsRace(RACE_MACHINE) and c:IsAttribute(ATTRIBUTE_DARK)
end
function mia.lockMachines(c,tp)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_FIELD)
	e:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
	e:SetTargetRange(1,0)
	e:SetTarget(function(_,tc) return not tc:IsRace(RACE_MACHINE) end)
	e:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(e,tp)
end
function mia.deploy(c,id,condition,limit)
	local e=Effect.CreateEffect(c)
	e:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e:SetType(EFFECT_TYPE_IGNITION)
	e:SetRange(LOCATION_HAND)
	if limit then e:SetCountLimit(1,id) end
	e:SetCondition(condition)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
			and e:GetHandler():IsCanBeSpecialSummoned(e,0,tp,false,false) end
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,e:GetHandler(),1,tp,LOCATION_HAND)
	end)
	e:SetOperation(function(e,tp)
		local tc=e:GetHandler()
		if tc:IsRelateToEffect(e) and Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
			Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP)
		end
	end)
	c:RegisterEffect(e)
end
function mia.onSummon(c,key,filter,mill)
	local category=mill and CATEGORY_TOGRAVE or CATEGORY_TOHAND+CATEGORY_SEARCH
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e:SetProperty(EFFECT_FLAG_DELAY)
	e:SetCategory(category)
	e:SetCode(EVENT_SUMMON_SUCCESS)
	e:SetCountLimit(1,key)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(filter,tp,LOCATION_DECK,0,1,nil) end
		Duel.SetOperationInfo(0,mill and CATEGORY_TOGRAVE or CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
	end)
	e:SetOperation(function(e,tp)
		Duel.Hint(HINT_SELECTMSG,tp,mill and HINTMSG_TOGRAVE or HINTMSG_ATOHAND)
		local g=Duel.SelectMatchingCard(tp,filter,tp,LOCATION_DECK,0,1,1,nil)
		if #g==0 then return end
		if mill then Duel.SendtoGrave(g,REASON_EFFECT)
		elseif Duel.SendtoHand(g,nil,REASON_EFFECT)>0 then Duel.ConfirmCards(1-tp,g) end
	end)
	c:RegisterEffect(e)
	local sp=e:Clone()
	sp:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(sp)
end
function mia.recycle(c,id)
	local function filter(tc) return mia.darkMachine(tc) and tc:IsAbleToDeck() end
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e:SetCategory(CATEGORY_TODECK+CATEGORY_DAMAGE+CATEGORY_DRAW)
	e:SetCode(EVENT_PHASE+PHASE_END)
	e:SetRange(LOCATION_GRAVE)
	e:SetCountLimit(1,id+200000)
	e:SetCondition(function(e,tp) return Duel.GetFieldGroupCount(tp,0,LOCATION_REMOVED)>0 end)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		local tc=e:GetHandler()
		if chk==0 then return tc:IsAbleToDeck() and Duel.IsPlayerCanDraw(tp,1)
			and Duel.IsExistingMatchingCard(filter,tp,LOCATION_GRAVE,0,1,tc) end
		Duel.SetOperationInfo(0,CATEGORY_TODECK,tc,2,tp,LOCATION_GRAVE)
		Duel.SetOperationInfo(0,CATEGORY_DAMAGE,nil,0,tp,300)
		Duel.SetOperationInfo(0,CATEGORY_DRAW,nil,0,tp,1)
	end)
	e:SetOperation(function(e,tp)
		local tc=e:GetHandler()
		if not tc:IsRelateToEffect(e) or not tc:IsAbleToDeck() then return end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
		local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(filter),tp,LOCATION_GRAVE,0,1,1,tc)
		if #g==0 then return end
		g:AddCard(tc)
		if Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)==2
			and g:FilterCount(Card.IsLocation,nil,LOCATION_DECK+LOCATION_EXTRA)==2 then
			Duel.Damage(tp,300,REASON_EFFECT)
			Duel.Draw(tp,1,REASON_EFFECT)
		end
	end)
	c:RegisterEffect(e)
end
-- Only prevent a moved card's own trigger for this move. Its other effects
-- (including ignition effects in the GY or continuous banished effects) survive.
function mia.suppressMove(e,tp,event)
	local block=Effect.CreateEffect(e:GetHandler())
	block:SetType(EFFECT_TYPE_FIELD)
	block:SetCode(EFFECT_CANNOT_ACTIVATE)
	block:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	block:SetTargetRange(1,1)
	block:SetValue(function(_,re)
		return re:GetCode()==event and re:GetHandler():GetReasonEffect()==e
	end)
	block:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(block,tp)
end
function mia.detach(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():CheckRemoveOverlayCard(tp,1,REASON_COST) end
	e:GetHandler():RemoveOverlayCard(tp,1,1,REASON_COST)
end
function mia.recoverXyz(c,id,summon)
	local function filter(tc,e,tp)
		if not mia.darkMachine(tc) then return false end
		if summon then return tc:IsCanBeSpecialSummoned(e,0,tp,false,false) end
		return tc:IsAbleToHand()
	end
	local category=summon and CATEGORY_SPECIAL_SUMMON or CATEGORY_TOHAND
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e:SetCategory(CATEGORY_TOEXTRA+CATEGORY_DAMAGE+category)
	e:SetCode(EVENT_PHASE+PHASE_END)
	e:SetRange(LOCATION_GRAVE)
	e:SetCountLimit(1,id+100000)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return e:GetHandler():IsAbleToExtra()
			and (not summon or Duel.GetLocationCount(tp,LOCATION_MZONE)>0)
			and Duel.IsExistingMatchingCard(filter,tp,LOCATION_DECK,0,1,nil,e,tp) end
		Duel.SetOperationInfo(0,CATEGORY_TOEXTRA,e:GetHandler(),1,tp,LOCATION_GRAVE)
		Duel.SetOperationInfo(0,CATEGORY_DAMAGE,nil,0,tp,300)
		Duel.SetOperationInfo(0,category,nil,1,tp,LOCATION_DECK)
	end)
	e:SetOperation(function(e,tp)
		local tc=e:GetHandler()
		if not tc:IsRelateToEffect(e) or Duel.SendtoDeck(tc,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)==0
			or not tc:IsLocation(LOCATION_EXTRA) then return end
		Duel.Damage(tp,300,REASON_EFFECT)
		if summon and Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
		Duel.Hint(HINT_SELECTMSG,tp,summon and HINTMSG_SPSUMMON or HINTMSG_ATOHAND)
		local g=Duel.SelectMatchingCard(tp,filter,tp,LOCATION_DECK,0,1,1,nil,e,tp)
		if #g==0 then return end
		if summon then Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP)
		elseif Duel.SendtoHand(g,nil,REASON_EFFECT)>0 then Duel.ConfirmCards(1-tp,g) end
	end)
	c:RegisterEffect(e)
end
function mia.powerCell(tc)
	return tc:IsFaceup() and tc:IsCode(39760)
end
function mia.drain(c,tp)
	local cells=Duel.GetMatchingGroup(mia.powerCell,tp,0,LOCATION_REMOVED,nil)
	local actors=cells:Filter(function(tc) return Era.OriginCode(tc)~=39760 end,nil)
	local index=0
	for cell in aux.Next(actors) do
		index=index+1
		local frame=(index>1 and 1 or 0)+(index<#actors and 2 or 0)
		Era.Trigger(c,"living_part",cell,200,cell,tp,frame)
	end
end
function mia.awake(e)
	return e:GetHandler():GetFlagEffect(39761)>0
end
function mia.xyz(c,id,rank)
	aux.AddXyzProcedure(c,mia.darkMachine,rank,2)
	c:EnableReviveLimit()
	-- The source writes the same persistent state for the three-monster
	-- threshold and Victim's rank-up, even if the count later falls.
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e:SetRange(LOCATION_MZONE)
	e:SetCode(EVENT_ADJUST)
	e:SetCondition(function(e,tp)
		return not mia.awake(e) and Duel.IsExistingMatchingCard(function(tc)
			return tc:IsFaceup() and tc:IsType(TYPE_MONSTER)
		end,tp,0,LOCATION_REMOVED,3,nil)
	end)
	e:SetOperation(function(e)
		e:GetHandler():RegisterFlagEffect(39761,RESET_EVENT+RESETS_STANDARD,0,1)
	end)
	c:RegisterEffect(e)
	mia.recoverXyz(c,id,rank==5)
	if rank==4 then
		local battle=Effect.CreateEffect(c)
		battle:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
		battle:SetCode(EVENT_BATTLE_START)
		battle:SetCondition(mia.awake)
		battle:SetOperation(function(e,tp) mia.drain(e:GetHandler(),tp) end)
		c:RegisterEffect(battle)
	end
end
function mia.banishGrave(e,tp,onlyMonsters)
	local g=Duel.GetMatchingGroup(aux.NecroValleyFilter(function(tc)
		return (not onlyMonsters or tc:IsType(TYPE_MONSTER)) and tc:IsAbleToRemove()
	end),tp,0,LOCATION_GRAVE,nil)
	if #g==0 then return end
	mia.suppressMove(e,tp,EVENT_REMOVE)
	if #g>3 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
		g=g:Select(tp,3,3,nil)
	end
	Duel.Remove(g,POS_FACEUP,REASON_EFFECT)
end
-- Reconstruction changes printed identity, unlike effects borrowing a name.
-- Restore the represented actor after the old card effects have been cleared.
function mia.convert(tc,code)
	local original,owner=Era.OriginCode(tc),Era.OriginOwner(tc)
	local copiedGender=tc:GetFlagEffectLabel(ERA_FLAG_COPIED_GENDER)
	if not tc:ReconstructMIA(code) then return false end
	Era.SetOrigin(tc,original,owner,nil,copiedGender)
	return true
end
function mia.convertible(tc)
	return tc:IsFaceup() and (not tc:IsType(TYPE_TOKEN) or Era.IsEraMonsterToken(tc)) and not tc:IsCode(39760)
		and Era.IsFemale(tc)
end
function mia.process(c,id)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_IGNITION)
	e:SetRange(LOCATION_GRAVE)
	e:SetCountLimit(1,id+100000)
	e:SetCondition(function(e,tp)
		return Duel.IsExistingMatchingCard(mia.convertible,tp,0,LOCATION_REMOVED,1,nil)
	end)
	e:SetCost(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return e:GetHandler():IsAbleToDeckAsCost() end
		Duel.SendtoDeck(e:GetHandler(),nil,SEQ_DECKBOTTOM,REASON_COST)
	end)
	e:SetOperation(function(e,tp)
		local g=Duel.GetMatchingGroup(mia.convertible,tp,0,LOCATION_REMOVED,nil)
		for tc in aux.Next(g) do
			if not tc:IsImmuneToEffect(e) and mia.convert(tc,39760) then
				Era.Trigger(e:GetHandler(),"torture_process",tc,400,tc)
			end
		end
	end)
	c:RegisterEffect(e)
end
SET_MIA=0xe34                --MIA (ERA MIA archetype)
SET_SEALED_TOYS=0xe35        --封淫具 (ERA Sealed Lewd Toys archetype)
SET_SUGAR_RUSH=0xe36         --シュガーラッシュ (ERA Sugar Rush archetype)
SET_TRAP_HOLE=0x4c
SET_SEEDBED=0xe39
SET_ERA_PAINTING=0xe3a
SET_DOT_ALC=0xe3b
SET_ANUSPHERE=0xe3c
SET_NEGUSTAR=0xe63
SET_BITCH=0xe64
SET_CLIMAX_MAGIC=0xe65
SET_YOU=0xe66
SET_GEMKNIGHT=0x1047
SET_GRAY_LOVE_DOLL=0xe3d
SET_BACTERIAN=0xe3e
SET_GUSTO=0x10

-- Hand Union procedure shared by Big, Evil and Bitch Tail. A legal wearer
-- takes priority over the fallback summon, including at resolution.
Era.Anusphere={}
do
	local T=Era.Anusphere
	local function host(tc) return tc:IsFaceup() and Era.IsGendered(tc) end
	local function summonable(tc,e,tp,p,pos,psychic)
		return tc:IsType(TYPE_MONSTER) and Era.IsFemale(tc) and (not psychic or tc:IsRace(RACE_PSYCHO))
			and tc:IsCanBeSpecialSummoned(e,0,tp,false,false,pos,p)
	end
	function T.equipEffect(c,code,value,condition)
		local e=Effect.CreateEffect(c)
		e:SetType(EFFECT_TYPE_EQUIP)
		e:SetCode(code)
		e:SetValue(value)
		if condition then e:SetCondition(condition) end
		c:RegisterEffect(e)
	end
	function T.union(c,id,after,replace)
		c:SetUniqueOnField(1,1,id,LOCATION_ONFIELD)
		local other=id==39553
		local src=other and LOCATION_GRAVE or id==39552 and LOCATION_DECK or LOCATION_HAND
		local pos=other and POS_FACEUP_DEFENSE or POS_FACEUP
		local opp=other and LOCATION_MZONE or 0
		local fit=Effect.CreateEffect(c)
		fit:SetType(EFFECT_TYPE_IGNITION)
		fit:SetRange(LOCATION_HAND)
		fit:SetCategory(CATEGORY_EQUIP+CATEGORY_SPECIAL_SUMMON)
		fit:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
			local p=other and 1-tp or tp
			local has=Duel.IsExistingMatchingCard(host,tp,LOCATION_MZONE,opp,1,nil)
			if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0 and c:CheckUniqueOnField(tp)
				and (has or Duel.GetLocationCount(p,LOCATION_MZONE)>0
					and Duel.IsExistingMatchingCard(summonable,p,src,0,1,c,e,tp,p,pos,id==39552)) end
			Duel.SetOperationInfo(0,CATEGORY_EQUIP,c,1,tp,LOCATION_HAND)
			if not has then Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,p,src) end
		end)
		fit:SetOperation(function(e,tp)
			if not c:IsRelateToEffect(e) or not c:CheckUniqueOnField(tp)
				or Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
			local tc
			if Duel.IsExistingMatchingCard(host,tp,LOCATION_MZONE,opp,1,nil) then
				Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
				tc=Duel.SelectMatchingCard(tp,host,tp,LOCATION_MZONE,opp,1,1,nil):GetFirst()
			else
				local p=other and 1-tp or tp
				if Duel.GetLocationCount(p,LOCATION_MZONE)<=0 then return end
				Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
				tc=Duel.SelectMatchingCard(tp,summonable,p,src,0,1,1,c,e,tp,p,pos,id==39552):GetFirst()
				if not tc or Duel.SpecialSummon(tc,0,tp,p,false,false,pos)==0 then return end
			end
			if not tc or not Duel.Equip(tp,c,tc) then return end
			local limit=Effect.CreateEffect(c)
			limit:SetType(EFFECT_TYPE_SINGLE)
			limit:SetCode(EFFECT_EQUIP_LIMIT)
			limit:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
			limit:SetReset(RESET_EVENT+RESETS_STANDARD)
			limit:SetValue(function(_,wearer) return wearer==tc end)
			c:RegisterEffect(limit)
			Era.Trigger(c,"tail_fit",tc,300,tc)
		end)
		c:RegisterEffect(fit)
		local release=Effect.CreateEffect(c)
		release:SetType(EFFECT_TYPE_IGNITION)
		release:SetRange(LOCATION_SZONE)
		release:SetCategory(CATEGORY_SPECIAL_SUMMON)
		release:SetCountLimit(1,id)
		release:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
			if chk==0 then return c:GetEquipTarget()~=nil and Duel.GetLocationCount(tp,LOCATION_MZONE)>0
				and c:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP_ATTACK) end
			Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,tp,LOCATION_SZONE)
		end)
		release:SetOperation(function(e,tp)
			local tc=c:GetEquipTarget()
			if not tc or not c:IsRelateToEffect(e) or Duel.GetLocationCount(tp,LOCATION_MZONE)<=0
				or not c:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP_ATTACK) then return end
			Era.Trigger(c,"tail_release",tc,300,tc)
			if Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP_ATTACK)>0 then after(c,tp,tc,e) end
		end)
		c:RegisterEffect(release)
		if not replace then return end
		local rewrite=Effect.CreateEffect(c)
		rewrite:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
		rewrite:SetCode(EVENT_CHAINING)
		rewrite:SetRange(LOCATION_SZONE)
		rewrite:SetCountLimit(1)
		rewrite:SetCondition(function(e,tp,eg,ep,ev,re)
			local tc=c:GetEquipTarget()
			return tc and tc==re:GetHandler() and re:IsActiveType(TYPE_MONSTER)
				and not tc:IsSetCard(SET_GUSTO) and Duel.IsChainDisablable(ev)
		end)
		rewrite:SetOperation(function(e,tp,eg,ep,ev,re)
			local tc=re:GetHandler()
			Duel.ChangeChainOperation(ev,function(_,p)
				Era.Trigger(c,"tail_replace",tc,300,tc)
				replace(c,p,tc)
			end)
		end)
		c:RegisterEffect(rewrite)
	end
end

-- The duel session resolves the saints from the controller's deck, not the revival materials.
function Era.LubellionReaction(c)
	if c and c:GetOriginalCode()==59740 and c:IsFaceup() and c:IsLocation(LOCATION_MZONE) and not c:IsDisabled() then
		Era.Trigger(c,"reaction",nil,0,c)
	end
end

-- JP 39630_赫の聖徒隷エクレシア.ERB L252-266 (リアクション効果).
-- Approved Branded decision: keep the initial equip trigger AND also fire on Battle/Main2/End Phase entry
-- (and Sealed Toys 79642-79644 field reactions) while face-up and equipped in the S/T Zone.
function Era.EcclesiaReaction(c)
	if c and c:GetOriginalCode()==39630 and c:IsFaceup() and c:IsLocation(LOCATION_SZONE) and not c:IsDisabled() then
		local ec=c:GetEquipTarget()
		if ec then Era.Trigger(c,"equip",ec,0,c) end
	end
end

Era.Toys={}
do
	local T=Era.Toys
	function T.isToy(c)
		local code=c:GetOriginalCode()
		return code>=79640 and code<=79644
	end
	function T.count(tp,distinct)
		local g=Duel.GetMatchingGroup(function(c) return c:IsFaceup() and T.isToy(c) end,tp,LOCATION_ONFIELD,0,nil)
		if distinct then return g:GetClassCount(Card.GetOriginalCode) end
		return g:GetCount()
	end
	function T.active(e)
		return Duel.IsExistingMatchingCard(function(c)
			return c:IsFaceup() and c:IsSetCard(SET_SEALED_TOYS) and c:IsType(TYPE_EFFECT) and not T.isToy(c)
		end,e:GetHandlerPlayer(),LOCATION_MZONE,0,1,nil)
	end
	local events={"gag","milker","clit_sucker","vibrator","anal_plug"}
	local pulses={"gag_pulse","milker_pulse","clit_sucker_pulse","vibrator_pulse","anal_plug_pulse"}
	function T.react(c,phase)
		if not c:IsFaceup() or not c:IsLocation(LOCATION_ONFIELD) or c:IsDisabled() then return end
		local tp=c:GetControler()
		local n=T.count(tp,true)
		local copies=1
		if phase then
			copies=copies+Duel.GetMatchingGroupCount(function(tc)
				return tc:IsCode(39607) and tc:IsFaceup() and not tc:IsDisabled()
			end,tp,LOCATION_MZONE,0,nil)
		end
		local trigger=(phase and pulses or events)[c:GetOriginalCode()-79639]
		for i=1,copies do Era.Trigger(c,trigger,nil,n) end
	end
	function T.init(c)
		local a=Effect.CreateEffect(c)
		a:SetType(EFFECT_TYPE_ACTIVATE)
		a:SetCode(EVENT_FREE_CHAIN)
		a:SetOperation(function(e) if e:GetHandler():IsRelateToEffect(e) then T.react(e:GetHandler()) end end)
		c:RegisterEffect(a)
		for _,phase in ipairs({PHASE_BATTLE_START,PHASE_MAIN2,PHASE_END}) do
			local e=Effect.CreateEffect(c)
			e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
			e:SetRange(LOCATION_ONFIELD)
			e:SetCode(EVENT_PHASE_START+phase)
			e:SetOperation(function(e) T.react(e:GetHandler(),true) end)
			c:RegisterEffect(e)
		end
	end
	function T.once(c,kind,event,condition,operation)
		T.init(c)
		local e=Effect.CreateEffect(c)
		e:SetType(EFFECT_TYPE_FIELD+kind)
		e:SetCode(event)
		e:SetRange(LOCATION_ONFIELD)
		e:SetCondition(function(e,...)
			return e:GetHandler():GetFlagEffect(c:GetOriginalCode())==0 and T.active(e) and condition(e,...)
		end)
		e:SetCost(function(e,tp,eg,ep,ev,re,r,rp,chk)
			if chk==0 then return true end
			c:RegisterFlagEffect(c:GetOriginalCode(),RESET_EVENT+RESETS_STANDARD+RESET_MSCHANGE,0,1)
		end)
		e:SetOperation(function(e,tp,...)
			-- 79642–44 call CARD_REACTION_EFFECT before the discard or negation.
			-- Only 79642 requires an opponent other than MASTER.
			local master=EraMasterPlayer or 0
			if Era.DuelistCode(1-tp)>0 and (c:GetOriginalCode()~=79642 or 1-tp~=master) then
				for side=0,1 do
					local player=side==0 and master or 1-master
					for seq=0,6 do Era.LubellionReaction(Duel.GetFieldCard(player,LOCATION_MZONE,seq)) end
					for seq=0,4 do Era.EcclesiaReaction(Duel.GetFieldCard(player,LOCATION_SZONE,seq)) end
				end
			end
			operation(e,tp,...)
		end)
		c:RegisterEffect(e)
	end
	function T.searchable(c,except)
		return c:IsSetCard(SET_SEALED_TOYS) and not c:IsCode(except) and c:IsAbleToHand()
	end
	function T.search(tp,except,loc)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(T.searchable),tp,loc,0,1,1,nil,except)
		if Duel.SendtoHand(g,nil,REASON_EFFECT)>0 then Duel.ConfirmCards(1-tp,g) end
	end
end

Era.Sugar={}
do
	local S=Era.Sugar
	function S.treat(c)
		return c:IsSetCard(SET_SUGAR_RUSH) and (c:IsType(TYPE_QUICKPLAY) or c:IsType(TYPE_TRAP))
	end
	function S.trip(c) return c:IsCode(79684,79685,79686) end
	function S.search(tp,loc,filter)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local function valid(c) return filter(c) and c:IsAbleToHand() end
		local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(valid),tp,loc,0,1,1,nil)
		if Duel.SendtoHand(g,nil,REASON_EFFECT)==0 then return false end
		Duel.ConfirmCards(1-tp,g)
		return true
	end
	local HAPPY=0x1e08
	local PLAYER=179680
	function S.player(p) return Duel.GetFlagEffectLabel(p,PLAYER) or 0 end
	function S.change(p,n)
		if Duel.GetFlagEffect(p,PLAYER)==0 then Duel.RegisterFlagEffect(p,PLAYER,0,0,1,0) end
		local prev=S.player(p)
		local nextVal=math.max(0,prev+n)
		Duel.SetFlagEffectLabel(p,PLAYER,nextVal)
		local delta=nextVal-prev
		if delta~=0 and Stage and Stage.Notify then
			pcall(Stage.Notify,"player_counter",p,delta,HAPPY)
		end
	end
	function S.total(p) return S.player(p)+Duel.GetCounter(p,LOCATION_ONFIELD,LOCATION_ONFIELD,HAPPY) end
	function S.marked(c) return c:IsFaceup() and c:GetCounter(HAPPY)>0 end
	function S.apply(e,tc,code,reset)
		local m=Effect.CreateEffect(e:GetHandler())
		m:SetType(EFFECT_TYPE_SINGLE)
		m:SetCode(code)
		m:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		m:SetReset(reset)
		tc:RegisterEffect(m)
	end
	function S.disable(e,tc,reset)
		Duel.NegateRelatedChain(tc,RESET_TURN_SET)
		S.apply(e,tc,EFFECT_DISABLE,reset)
		S.apply(e,tc,EFFECT_DISABLE_EFFECT,reset)
	end
	function S.spawn(e,tp,n)
		for i=1,n do
			if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0
				or not Duel.IsPlayerCanSpecialSummonMonster(tp,179680,0,TYPE_MONSTER+TYPE_NORMAL+TYPE_TOKEN,0,0,1,RACE_FAIRY,ATTRIBUTE_DARK)
				or not Duel.SelectYesNo(tp,aux.Stringid(179680,0)) then return end
			local token=Duel.CreateToken(tp,179680)
			if Duel.SpecialSummon(token,0,tp,tp,false,false,POS_FACEUP)==0 then return end
			local def=Effect.CreateEffect(token)
			def:SetType(EFFECT_TYPE_SINGLE)
			def:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
			def:SetRange(LOCATION_MZONE)
			def:SetCode(EFFECT_UPDATE_DEFENSE)
			def:SetValue(function(e) return 300*S.player(1-e:GetHandlerPlayer()) end)
			Era.RegisterTokenEffect(token,def)
			local rep=Effect.CreateEffect(token)
			rep:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
			rep:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
			rep:SetRange(LOCATION_MZONE)
			rep:SetCode(EFFECT_DESTROY_REPLACE)
			rep:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
				if chk==0 then return S.player(1-tp)>0 and token:IsReason(REASON_BATTLE+REASON_EFFECT) and not token:IsReason(REASON_REPLACE) end
				return Duel.SelectYesNo(tp,aux.Stringid(179680,1))
			end)
			rep:SetOperation(function(_,tp) S.change(1-tp,-1) end)
			Era.RegisterTokenEffect(token,rep)
		end
	end
	function S.extraSummon(e,tp)
		local function filter(c)
			return c:IsSetCard(SET_SUGAR_RUSH) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
				and Duel.GetLocationCountFromEx(tp,tp,nil,c)>0
		end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local tc=Duel.SelectMatchingCard(tp,filter,tp,LOCATION_EXTRA,0,1,1,nil):GetFirst()
		return tc and Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP)>0
	end
	function S.redraw(p)
		local g=Duel.GetFieldGroup(p,LOCATION_HAND,0)
		if g:GetCount()==0 then return end
		Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)
		local n=g:FilterCount(Card.IsLocation,nil,LOCATION_DECK)
		if n>0 then Duel.Draw(p,n,REASON_EFFECT) end
	end
	function S.lock(e,p,code,filter)
		local m=Effect.CreateEffect(e:GetHandler())
		m:SetType(EFFECT_TYPE_FIELD)
		m:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
		m:SetCode(code)
		m:SetTargetRange(0,1)
		if code==EFFECT_CANNOT_ACTIVATE then m:SetValue(filter)
		elseif filter then m:SetTarget(filter) end
		m:SetReset(RESET_PHASE+PHASE_END)
		Duel.RegisterEffect(m,p)
	end
	function S.init(c,player,monster)
		local a=Effect.CreateEffect(c)
		a:SetType(EFFECT_TYPE_ACTIVATE)
		a:SetCode(EVENT_FREE_CHAIN)
		a:SetCountLimit(1,c:GetOriginalCode()+EFFECT_COUNT_CODE_OATH)
		a:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
			if chk==0 then return true end
			local useMonster=Duel.IsExistingMatchingCard(Card.IsFaceup,tp,0,LOCATION_MZONE,1,nil)
				and Duel.SelectOption(tp,aux.Stringid(c:GetOriginalCode(),0),aux.Stringid(c:GetOriginalCode(),1))==1
			e:SetLabel(useMonster and 1 or 0)
			if useMonster then
				Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
				local tc=Duel.SelectMatchingCard(tp,Card.IsFaceup,tp,0,LOCATION_MZONE,1,1,nil):GetFirst()
				tc:CreateEffectRelation(e)
				e:SetLabelObject(tc)
			end
		end)
		a:SetOperation(function(e,tp)
			local tc
			if e:GetLabel()==1 then
				tc=e:GetLabelObject()
				if not tc:IsRelateToEffect(e) or not tc:IsControler(1-tp) or not tc:IsFaceup()
					or not tc:IsLocation(LOCATION_MZONE) or tc:IsImmuneToEffect(e) then return end
				tc:ReleaseEffectRelation(e)
				tc:EnableCounterPermit(HAPPY,LOCATION_MZONE)
				if not tc:IsCanAddCounter(HAPPY,1) then return end
				Era.Trigger(c,"sugar_drug",tc,tc:GetCounter(HAPPY)+1)
				if not tc:AddCounter(HAPPY,1) then return end
			else
				-- No card target identifies the opposing duelist. Queue the cue before the gain.
				Era.Trigger(c,"sugar_drug",nil,S.player(1-tp)+1,nil,tp)
				S.change(1-tp,1)
			end
			Duel.Recover(1-tp,100*S.total(1-tp),REASON_EFFECT)
			if Duel.SelectYesNo(tp,aux.Stringid(c:GetOriginalCode(),2)) then
				if tc then monster(e,tp,tc) else player(e,tp,S.player(1-tp)) end
			end
		end)
		c:RegisterEffect(a)
	end
	function S.friend(c) return c:IsFaceup() and c:IsCode(179680) end
	function S.noMaterial(c,reset,condition)
		for _,code in ipairs({EFFECT_CANNOT_BE_FUSION_MATERIAL,EFFECT_CANNOT_BE_SYNCHRO_MATERIAL,
				EFFECT_CANNOT_BE_XYZ_MATERIAL,EFFECT_CANNOT_BE_LINK_MATERIAL}) do
			local e=Effect.CreateEffect(c)
			e:SetType(EFFECT_TYPE_SINGLE)
			e:SetCode(code)
			e:SetValue(1)
			if condition then
				e:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
				e:SetRange(LOCATION_MZONE)
				e:SetCondition(condition)
			else
				e:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
				e:SetReset(reset)
			end
			c:RegisterEffect(e)
		end
	end
	function S.extra(c,operation,count,target)
		c:EnableReviveLimit()
		for _,code in ipairs({EFFECT_CANNOT_BE_BATTLE_TARGET,EFFECT_CANNOT_BE_EFFECT_TARGET}) do
			local e=Effect.CreateEffect(c)
			e:SetType(EFFECT_TYPE_SINGLE)
			e:SetRange(LOCATION_MZONE)
			e:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
			e:SetCode(code)
			e:SetCondition(function(e) return Duel.IsExistingMatchingCard(S.friend,e:GetHandlerPlayer(),LOCATION_MZONE,0,1,nil) end)
			e:SetValue(1)
			c:RegisterEffect(e)
		end
		S.noMaterial(c,nil,function(e)
			return not Duel.IsExistingMatchingCard(function(tc) return tc:IsFaceup() and tc:IsCode(79684) end,
				e:GetHandlerPlayer(),LOCATION_FZONE,0,1,nil)
		end)
		-- eraOCG2 59680/59681/59682: 效果后诱发 ("「シュガァラッシュ」魔法・罠カードが発動した場合に発動できる").
		-- Must be TRIGGER_O + EVENT_CHAIN_SOLVED + EFFECT_FLAG_DELAY (not QUICK_O + EVENT_CHAINING) so multiple
		-- Sugar Rush monsters and 79684 enter SEGOC (自排连锁) together in the new chain after resolution.
		local e=Effect.CreateEffect(c)
		e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
		e:SetProperty(EFFECT_FLAG_DELAY)
		e:SetRange(LOCATION_MZONE)
		e:SetCode(EVENT_CHAIN_SOLVED)
		e:SetCondition(function(e,tp,eg,ep,ev,re) return re:IsHasType(EFFECT_TYPE_ACTIVATE) and S.treat(re:GetHandler()) end)
		if count then e:SetCountLimit(1,count) end
		if target then e:SetTarget(target) end
		e:SetOperation(operation)
		c:RegisterEffect(e)
	end
end

function Era.IsSeedbed(c)
	return (not c:IsLocation(LOCATION_ONFIELD) or c:IsFaceup()) and c:IsSetCard(SET_SEEDBED)
end
function Era.MarkSeedbed(c)
	if not c:IsLocation(LOCATION_ONFIELD) or not c:IsFaceup() then return false end
	if not c:IsSetCard(SET_SEEDBED) then
		local e=Effect.CreateEffect(c)
		e:SetType(EFFECT_TYPE_SINGLE)
		e:SetCode(EFFECT_ADD_SETCODE)
		e:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		e:SetValue(SET_SEEDBED)
		e:SetReset(RESET_EVENT+RESETS_STANDARD)
		c:RegisterEffect(e)
	end
	return true
end
function Era.PlaceSeedbed(c,tp,p)
	p=p or tp
	if Duel.GetLocationCount(p,LOCATION_SZONE)<=0 or not c:IsCanBePlacedOnField(p)
		or not Duel.MoveToField(c,tp,p,LOCATION_SZONE,POS_FACEUP,true) then return false end
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_SINGLE)
	e:SetCode(EFFECT_CHANGE_TYPE)
	e:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	e:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
	e:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_MSCHANGE-RESET_TURN_SET)
	c:RegisterEffect(e)
	return Era.MarkSeedbed(c)
end
-- Painting Spells and Traps that become monsters and take a Seedbed's identity.
function Era.PaintingActivation(c,code,attribute,lv,stat,princess)
	local e=Effect.CreateEffect(c)
	e:SetDescription(aux.Stringid(code,0))
	e:SetType(EFFECT_TYPE_ACTIVATE)
	e:SetCode(EVENT_FREE_CHAIN)
	e:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e:SetCountLimit(1,code)
	if princess then e:SetCondition(function() return Duel.IsMainPhase() end) end
	local function canSummon(tp)
		return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and Duel.IsPlayerCanSpecialSummonMonster(tp,code,
			SET_ERA_PAINTING,TYPE_MONSTER+TYPE_EFFECT,stat,stat,lv,RACE_FIEND,attribute)
	end
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return canSummon(tp) end
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
	end)
	local own,opp=princess and LOCATION_DECK or LOCATION_GRAVE,princess and LOCATION_MZONE or LOCATION_GRAVE
	local function eligible(tc,tp,e)
		local p=princess and tp or tc:GetOwner()
		return Era.IsFemale(tc) and (not tc:IsLocation(LOCATION_MZONE) or tc:IsFaceup())
			and not tc:IsImmuneToEffect(e) and tc:IsCanBePlacedOnField(p) and Duel.GetLocationCount(p,LOCATION_SZONE)>0
	end
	local filter=princess and eligible or aux.NecroValleyFilter(eligible)
	e:SetOperation(function(e,tp)
		if not c:IsRelateToEffect(e) or not canSummon(tp) then return end
		c:AddMonsterAttribute(TYPE_EFFECT,attribute,RACE_FIEND,lv,stat,stat)
		if Duel.SpecialSummon(c,0,tp,tp,true,false,POS_FACEUP)==0
			or not Duel.IsExistingMatchingCard(filter,tp,own,opp,1,nil,tp,e)
			or not Duel.SelectYesNo(tp,aux.Stringid(code,0)) then return end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
		local tc=Duel.SelectMatchingCard(tp,filter,tp,own,opp,1,1,nil,tp,e):GetFirst()
		if not tc then return end
		local name,level,origin,owner=tc:GetCode(),tc:GetOriginalLevel(),Era.OriginCode(tc),Era.OriginOwner(tc)
		if not Era.PlaceSeedbed(tc,tp,princess and tp or tc:GetOwner()) then return end
		Era.Trigger(c,"painting_capture",tc,300)
		local reset=RESET_EVENT+RESETS_STANDARD+RESET_MSCHANGE
		Era.SetOrigin(c,origin,owner,reset)
		local extra=Effect.CreateEffect(c)
		extra:SetType(EFFECT_TYPE_SINGLE)
		extra:SetCode(EFFECT_ADD_CODE)
		extra:SetValue(name)
		extra:SetReset(reset)
		c:RegisterEffect(extra)
		if princess and level>0 then
			local atk=extra:Clone()
			atk:SetCode(EFFECT_UPDATE_ATTACK)
			atk:SetValue(level*200)
			c:RegisterEffect(atk)
		end
	end)
	c:RegisterEffect(e)
end
-- Blue Archive: Gehenna. Only install a destruction listener for duels that use it.
Era.Gehenna={}
do
	local G=Era.Gehenna
	function G.track()
		if G.tracking then return end
		G.tracking=true
		local e=Effect.GlobalEffect()
		e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
		e:SetCode(EVENT_DESTROYED)
		e:SetOperation(function(e,tp,eg)
			G.count=G.destroyed()+#eg
			G.turn=Duel.GetTurnCount()
		end)
		Duel.RegisterEffect(e,0)
	end
	function G.destroyed()
		return G.turn==Duel.GetTurnCount() and G.count or 0
	end
	function G.effect(c,n,kind,code,zone,category,condition,cost,target,operation,flags,limit)
		local id=c:GetOriginalCode()
		local e=Effect.CreateEffect(c)
		e:SetDescription(aux.Stringid(id,n))
		e:SetType(kind)
		if code then e:SetCode(code) end
		if zone then e:SetRange(zone) end
		if category then e:SetCategory(category) end
		if condition then e:SetCondition(condition) end
		if cost then e:SetCost(cost) end
		if target then e:SetTarget(target) end
		e:SetOperation(operation)
		if flags then e:SetProperty(flags) end
		e:SetCountLimit(1,id+(n-1)*100000+(limit or 0))
		c:RegisterEffect(e)
		return e
	end
	function G.single(c,source,code,value,reset)
		local e=Effect.CreateEffect(source)
		e:SetType(EFFECT_TYPE_SINGLE)
		e:SetCode(code)
		if value then e:SetValue(value) end
		e:SetReset(reset or RESET_EVENT+RESETS_STANDARD)
		c:RegisterEffect(e)
	end
	function G.zero(c,source)
		G.single(c,source,EFFECT_SET_ATTACK_FINAL,0)
		G.single(c,source,EFFECT_SET_DEFENSE_FINAL,0)
	end
	function G.changed(c)
		return c:IsFaceup() and c:IsType(TYPE_MONSTER) and
			(c:GetAttack()~=c:GetTextAttack() or (not c:IsType(TYPE_LINK) and c:GetDefense()~=c:GetTextDefense())
			or c:GetLevel()~=c:GetOriginalLevel() or c:GetRank()~=c:GetOriginalRank()
			or (c:IsType(TYPE_LINK) and c:GetLink()~=c:GetOriginalLink()))
	end
	function G.detach(e,tp,eg,ep,ev,re,r,rp,chk)
		local c=e:GetHandler()
		if chk==0 then return c:CheckRemoveOverlayCard(tp,1,REASON_COST) end
		c:RemoveOverlayCard(tp,1,1,REASON_COST)
	end
	function G.destroyOwn(tp,reason)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
		local g=Duel.SelectMatchingCard(tp,Card.IsDestructable,tp,LOCATION_HAND+LOCATION_ONFIELD,0,1,1,nil)
		return #g>0 and Duel.Destroy(g,reason or REASON_EFFECT)>0
	end
	function G.st(c)
		return c:IsSetCard(Era.SET_GEHENNA) and c:IsType(TYPE_SPELL+TYPE_TRAP)
	end
	function G.spring(c)
		return c:IsFaceup() and c:IsSetCard(Era.SET_HOTSPRINGSDEPT) and c:IsType(TYPE_SPELL+TYPE_TRAP)
	end
	function G.token(tp)
		if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
		local tc=Duel.CreateToken(tp,106030)
		Duel.MoveToField(tc,tp,tp,LOCATION_SZONE,POS_FACEUP,true)
	end
	function G.backrow(c)
		return c:GetSequence()<5
	end
	function G.backrowTarget(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
		if chkc then return chkc:IsLocation(LOCATION_SZONE) and G.backrow(chkc) end
		if chk==0 then return Duel.IsExistingTarget(G.backrow,tp,LOCATION_SZONE,LOCATION_SZONE,1,nil) end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
		local g=Duel.SelectTarget(tp,G.backrow,tp,LOCATION_SZONE,LOCATION_SZONE,1,1,nil)
		Duel.SetOperationInfo(0,CATEGORY_DESTROY,g,1,0,0)
	end
	function G.endPhase(c,tp,banish)
		local e=Effect.CreateEffect(c)
		e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
		e:SetRange(LOCATION_MZONE)
		e:SetCode(EVENT_PHASE+PHASE_END)
		e:SetCountLimit(1)
		e:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		e:SetOperation(function(e)
			if banish then Duel.Remove(e:GetHandler(),POS_FACEUP,REASON_EFFECT)
			else Duel.Destroy(e:GetHandler(),REASON_EFFECT) end
		end)
		e:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
		c:RegisterEffect(e,true)
	end
	-- The three main-deck Gourmet members share the level increase and revival.
	function G.gourmet(c,id)
		local loc=id==6027 and LOCATION_GRAVE or LOCATION_DECK
		local function filter(tc)
			if id==6025 then return tc:IsSetCard(Era.SET_GEHENNA) and tc:IsType(TYPE_MONSTER) and tc:IsDestructable() end
			if id==6026 then return tc:IsSetCard(Era.SET_GOURMETRESEARCH) and tc:IsType(TYPE_MONSTER) and tc:IsAbleToHand() end
			return tc:IsSetCard(Era.SET_GEHENNA) and tc:IsAbleToHand()
		end
		local function target(e,tp,eg,ep,ev,re,r,rp,chk)
			if chk==0 then return Duel.IsExistingMatchingCard(filter,tp,loc,0,1,nil) end
			Duel.SetOperationInfo(0,CATEGORY_DESTROY,nil,1,tp,id==6025 and loc or LOCATION_HAND+LOCATION_ONFIELD)
			if id~=6025 then Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,loc) end
		end
		local function operation(e,tp)
			Duel.Hint(HINT_SELECTMSG,tp,id==6025 and HINTMSG_DESTROY or HINTMSG_ATOHAND)
			local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(filter),tp,loc,0,1,1,nil)
			if #g==0 then return end
			if id==6025 then
				if Duel.Destroy(g,REASON_EFFECT)==0 then return end
			else
				if Duel.SendtoHand(g,nil,REASON_EFFECT)==0 then return end
				Duel.ConfirmCards(1-tp,g)
				if not G.destroyOwn(tp) then return end
			end
			if c:IsFaceup() and c:IsRelateToEffect(e) then
				Duel.BreakEffect()
				G.single(c,c,EFFECT_UPDATE_LEVEL,2)
			end
		end
		G.effect(c,1,EFFECT_TYPE_IGNITION,nil,LOCATION_MZONE,CATEGORY_DESTROY+(id==6025 and 0 or CATEGORY_TOHAND),
			nil,nil,target,operation)
		local function revive(tc,e,tp)
			return tc:IsCode(id) and tc:IsCanBeSpecialSummoned(e,0,tp,false,false)
		end
		local function condition(e,tp)
			return Duel.GetTurnPlayer()==tp and c:IsReason(REASON_BATTLE+REASON_EFFECT)
		end
		local function sptg(e,tp,eg,ep,ev,re,r,rp,chk)
			if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
				and Duel.IsExistingMatchingCard(revive,tp,LOCATION_GRAVE,0,1,nil,e,tp) end
			Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_GRAVE)
		end
		local function spop(e,tp)
			if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
			local tc=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(revive),tp,LOCATION_GRAVE,0,1,1,nil,e,tp):GetFirst()
			if tc and Duel.SpecialSummonStep(tc,0,tp,tp,false,false,POS_FACEUP) then
				G.zero(tc,c)
				Duel.SpecialSummonComplete()
			end
		end
		G.effect(c,2,EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O,EVENT_DESTROYED,nil,CATEGORY_SPECIAL_SUMMON,
			condition,nil,sptg,spop,EFFECT_FLAG_DELAY)
	end
end

SET_ARGOSTARS=0x1c1 --阿尔戈☆群星 (official OCG setcode)
SET_DRAGONMAID=0x133 --半龙女仆 (official OCG setcode)

-- Slime effects share the same field category with Tentacle. A placed card
-- remains a Monster Card for material checks even while treated as a Spell.
Era.Slime={}
do
local S=Era.Slime
function S.effect(c,index,kind,range,code,category,operation,limit)
	local e=Effect.CreateEffect(c)
	local id=c:GetOriginalCode()
	e:SetDescription(aux.Stringid(id,index))
	e:SetType(kind)
	if range then e:SetRange(range) end
	if code then e:SetCode(code) end
	if category then e:SetCategory(category) end
	-- The core records rechargeable effects when they are registered.
	if limit=="copy" then e:SetCountLimit(1)
	elseif limit~="unlimited" then e:SetCountLimit(1,limit or id+index*100000) end
	e:SetOperation(operation)
	c:RegisterEffect(e)
	return e
end
function S.onSummon(c,index,category,op,tg)
	local e=S.effect(c,index,EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O,nil,EVENT_SUMMON_SUCCESS,category,op)
	e:SetProperty(EFFECT_FLAG_DELAY)
	if tg then e:SetTarget(tg) end
	local e2=e:Clone()
	e2:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(e2)
end
function S.choose(tp,f,own,opp,msg,...)
	Duel.Hint(HINT_SELECTMSG,tp,msg or HINTMSG_FACEUP)
	return Duel.SelectMatchingCard(tp,f,tp,own,opp,1,1,nil,...):GetFirst()
end
function S.add(tp,c)
	if c and Duel.SendtoHand(c,nil,REASON_EFFECT)>0 then Duel.ConfirmCards(1-tp,c) end
end
function S.small(c,e,tp)
	return c:IsSetCard(SET_SLIME) and c:IsLevelBelow(4) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function S.count(tp)
	return Duel.GetMatchingGroupCount(Era.IsSeedbed,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,nil)
end
function S.returnCost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsAbleToDeckAsCost() end
	Duel.SendtoDeck(c,nil,SEQ_DECKSHUFFLE,REASON_COST)
end
function S.canPlace(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and Duel.GetLocationCount(c:GetOwner(),LOCATION_SZONE)>0
		and c:IsCanBePlacedOnField(c:GetOwner())
end
function S.place(e,tp,c,intensity,side)
	if not c or c:IsImmuneToEffect(e) or not Era.PlaceSeedbed(c,tp,side or c:GetOwner()) then return false end
	Era.Trigger(e:GetHandler(),"slime_seedbed",c,intensity)
	return true
end
function S.hasGY(tp)
	return Duel.IsExistingMatchingCard(S.canPlace,tp,LOCATION_GRAVE,LOCATION_GRAVE,1,nil)
end
function S.fromGY(e,tp,intensity)
	return S.place(e,tp,S.choose(tp,aux.NecroValleyFilter(S.canPlace),LOCATION_GRAVE,LOCATION_GRAVE),intensity)
end
end

do
local S=Era.Slime
local function nonbed(c)
	return not Era.IsSeedbed(c) and c:IsAbleToGrave()
end
function S.sendTarget(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(nonbed,tp,0,LOCATION_ONFIELD,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,1-tp,LOCATION_ONFIELD)
end
function S.sendOpponent(tp)
	local tc=S.choose(tp,nonbed,0,LOCATION_ONFIELD,HINTMSG_TOGRAVE)
	return tc and Duel.SendtoGrave(tc,REASON_EFFECT)>0 and tc:IsLocation(LOCATION_GRAVE)
end
function S.icePlace(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return false end
	if Duel.GetLocationCount(c:GetOwner(),LOCATION_SZONE)<=0 then
		return Duel.SendtoGrave(c,REASON_EFFECT)>0
	end
	return S.place(e,tp,c,100)
end
local function destroyedWater(c,tp)
	return c:IsPreviousLocation(LOCATION_MZONE) and c:GetPreviousControler()==tp
		and c:IsReason(REASON_BATTLE+REASON_EFFECT) and c:GetPreviousAttributeOnField()&ATTRIBUTE_WATER~=0
end
function S.other(c,e,tp)
	return not c:IsCode(e:GetHandler():GetOriginalCode()) and c:IsSetCard(SET_SLIME)
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function S.icejade(c,alias)
	local name=Effect.CreateEffect(c)
	name:SetType(EFFECT_TYPE_SINGLE)
	name:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	name:SetCode(EFFECT_ADD_CODE)
	name:SetValue(alias)
	c:RegisterEffect(name)
	if c:GetOriginalCode()<39757 then return end
	local loc=LOCATION_HAND+LOCATION_DECK
	local e=S.effect(c,1,EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O,LOCATION_SZONE,EVENT_DESTROYED,CATEGORY_SPECIAL_SUMMON,function(e,tp)
		if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
		local tc=S.choose(tp,S.other,loc,0,HINTMSG_SPSUMMON,e,tp)
		if tc and Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP)>0 then Era.Trigger(c,"slime_birth",c,100) end
	end)
	e:SetProperty(EFFECT_FLAG_DELAY)
	e:SetCondition(function(e,tp,eg) return eg:IsExists(destroyedWater,1,nil,tp) end)
	e:SetCost(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return c:IsAbleToGraveAsCost() end
		Duel.SendtoGrave(c,REASON_COST)
	end)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and Duel.IsExistingMatchingCard(S.other,tp,loc,0,1,nil,e,tp) end
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,loc)
	end)
end
end

do
local S=Era.Slime
function S.recruit(c,e,tp)
	return c:IsSetCard(SET_SLIME) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function S.material(c)
	return c:IsFusionType(TYPE_MONSTER) or (c:IsLocation(LOCATION_SZONE) and c:GetOriginalType()&TYPE_MONSTER~=0)
end
function S.level(c)
	if c:IsLocation(LOCATION_SZONE) then return c:GetOriginalLevel() end
	return c:GetLevel()
end
local function options(e,tp,opt)
	local c=e:GetHandler()
	local first=opt.first and c or nil
	local function material(tc)
		return (not tc:IsLocation(LOCATION_SZONE) or tc:IsFaceup())
			and (tc:IsControler(tp) or not tc:IsLocation(LOCATION_ONFIELD) or tc:IsFaceup())
			and S.material(tc) and not tc:IsImmuneToEffect(e)
			and (not opt.shuffle or tc:IsAbleToDeck())
	end
	local mg=Duel.GetMatchingGroup(aux.NecroValleyFilter(material),tp,opt.own,opt.opp or 0,opt.exclude)
	local function legal(tc)
		local code=tc:GetOriginalCode()
		if first and code>=59750 and code<=59753 then
			if not S.first(first,code) then return false end
			if code==59751 then
				local valid=mg:Filter(function(mc) return mc==first or S.level(mc)>=5 end,nil)
				return tc:IsCanBeSpecialSummoned(e,SUMMON_TYPE_FUSION,tp,false,false)
					and (not opt.code or tc:IsCode(opt.code)) and tc:CheckFusionMaterial(valid,first,tp)
			end
		end
		return tc:IsType(TYPE_FUSION) and (not opt.code or tc:IsCode(opt.code))
			and (not opt.water or (tc:IsRace(RACE_ELEMENTAL) and tc:IsAttribute(ATTRIBUTE_WATER)))
			and tc:IsCanBeSpecialSummoned(e,SUMMON_TYPE_FUSION,tp,false,false)
			and tc:CheckFusionMaterial(mg,first,tp)
	end
	return Duel.GetMatchingGroup(legal,tp,LOCATION_EXTRA,0,nil),mg,first
end
function S.fusionTarget(opt)
	return function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then
			local choices=options(e,tp,opt)
			return #choices>0
		end
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA)
	end
end
function S.fuse(e,tp,opt)
	if opt.first and not e:GetHandler():IsRelateToEffect(e) then return end
	local choices,mg,first=options(e,tp,opt)
	if #choices==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local fc=choices:Select(tp,1,1,nil):GetFirst()
	if first and fc:IsCode(59751) then mg=mg:Filter(function(mc) return mc==first or S.level(mc)>=5 end,nil) end
	local g=Duel.SelectFusionMaterial(tp,fc,mg,first,tp)
	if not g or #g==0 then return end
	S.firstMaterial,S.iceName=first,opt.inherit
	fc:SetMaterial(g)
	S.firstMaterial,S.iceName=nil,nil
	local reason=REASON_EFFECT+REASON_MATERIAL+REASON_FUSION
	if opt.shuffle then Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,reason)
	else Duel.SendtoGrave(g,reason) end
	Duel.BreakEffect()
	if Duel.SpecialSummon(fc,SUMMON_TYPE_FUSION,tp,tp,false,false,POS_FACEUP)>0 then fc:CompleteProcedure() end
end
function S.iceFusion(c,opt)
	local e=S.effect(c,2,EFFECT_TYPE_IGNITION,LOCATION_SZONE,nil,CATEGORY_SPECIAL_SUMMON+CATEGORY_FUSION_SUMMON,function(e,tp)
		S.fuse(e,tp,opt)
	end)
	e:SetTarget(S.fusionTarget(opt))
end
end

-- A Fusion group is unordered. Keep the required first material separate,
-- then choose a legal second slot. The Icejade procedures override that slot.
do
local S=Era.Slime
function S.first(c,id)
	return c:IsFusionSetCard(SET_SLIME) and (id~=59752 or S.level(c)>=5) and (id~=59753 or S.level(c)>=7)
end
local function second(tc,id)
	return S.material(tc) and (id~=59751 or S.level(tc)>=5)
end
function S.fusion(c)
	local id=c:GetOriginalCode()
	c:EnableReviveLimit()
	local f=function(tc) return S.first(tc,id) end
	local g=function(tc) return second(tc,id) end
	if id==59752 then aux.AddFusionProcMix(c,false,true,f,g,g)
	else aux.AddFusionProcMix(c,false,true,f,g) end
	local candidates={}
	local check=Effect.CreateEffect(c)
	check:SetType(EFFECT_TYPE_SINGLE)
	check:SetCode(EFFECT_MATERIAL_CHECK)
	check:SetValue(function()
		candidates={}
		local mats=c:GetMaterial()
		local forced=S.firstMaterial
		for tc in aux.Next(mats) do
			if (S.iceName and tc==forced) or (not S.iceName and tc~=forced and second(tc,id)
				and (forced or mats:IsExists(f,1,tc))) then
				candidates[tc]={Era.OriginCode(tc),Era.OriginOwner(tc),Era.IsFemale(tc)}
			end
		end
	end)
	c:RegisterEffect(check)
	local copy=Effect.CreateEffect(c)
	copy:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	copy:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	copy:SetCode(EVENT_SPSUMMON_SUCCESS)
	copy:SetCondition(function() return c:IsSummonType(SUMMON_TYPE_FUSION) end)
	copy:SetOperation(function(e,tp)
		local choices=c:GetMaterial():Filter(function(tc) return candidates[tc]~=nil end,nil)
		if #choices==0 then return end
		local tc=choices:GetFirst()
		if #choices>1 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FMATERIAL)
			tc=choices:Select(tp,1,1,nil):GetFirst()
		end
		local data=candidates[tc]
		candidates={}
		if not data[3] then return end
		local reset=RESET_EVENT+RESETS_STANDARD
		Era.SetOrigin(c,data[1],data[2],reset)
		local name=Effect.CreateEffect(c)
		name:SetType(EFFECT_TYPE_SINGLE)
		name:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		name:SetCode(EFFECT_ADD_CODE)
		name:SetValue(data[1])
		name:SetReset(reset)
		c:RegisterEffect(name)
	end)
	c:RegisterEffect(copy)
	if id~=59752 then
		local protect=Effect.CreateEffect(c)
		protect:SetType(EFFECT_TYPE_SINGLE)
		protect:SetCode(EFFECT_INDESTRUCTABLE_BATTLE)
		protect:SetCondition(function() return c:IsAttackPos() end)
		protect:SetValue(1)
		c:RegisterEffect(protect)
	end
end
end

-- Millennium Science School. A Monster Card placed as a Continuous Spell keeps its printed type
-- for "Monster Card" filters, but is not a monster in the Monster Zone.
function Era.MillenniumMonster(c,setcode)
	return (not c:IsOnField() or c:IsFaceup()) and (c:GetOriginalType()&TYPE_MONSTER)~=0
		and c:IsSetCard(setcode or Era.SET_MILLENNIUM)
end
function Era.MillenniumLink(c,setcode)
	return Era.MillenniumMonster(c,setcode) and (c:GetOriginalType()&TYPE_LINK)~=0
end
function Era.MillenniumPlaceable(c,tp)
	return Era.MillenniumMonster(c) and c:IsCanBePlacedOnField(tp)
end
function Era.MillenniumPlace(e,tp,c)
	if not c or Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 or c:IsImmuneToEffect(e)
		or not c:IsCanBePlacedOnField(tp) or not Duel.MoveToField(c,tp,tp,LOCATION_SZONE,POS_FACEUP,true) then return false end
	local ec=Effect.CreateEffect(e:GetHandler())
	ec:SetType(EFFECT_TYPE_SINGLE)
	ec:SetCode(EFFECT_CHANGE_TYPE)
	ec:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	ec:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
	ec:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_MSCHANGE-RESET_TURN_SET)
	c:RegisterEffect(ec)
	return true
end
function Era.MillenniumSelectPlace(e,tp,loc,filter,exclude,max,...)
	local free=Duel.GetLocationCount(tp,LOCATION_SZONE) -- Ignore the second result (occupied zones).
	local n=math.min(max or 1,free)
	if n<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(filter),tp,loc,0,1,n,exclude,tp,...)
	for tc in aux.Next(g) do Era.MillenniumPlace(e,tp,tc) end
end
function Era.MillenniumSelfTarget(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,tp,c:GetLocation())
end
function Era.MillenniumSelfSummon(e,tp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
		return Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)>0
	end
	return false
end
function Era.CCSummon(c,id)
	local e=Effect.CreateEffect(c)
	e:SetDescription(aux.Stringid(id,2))
	e:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e:SetType(EFFECT_TYPE_IGNITION)
	e:SetRange(LOCATION_SZONE)
	e:SetCountLimit(1,id+200000)
	e:SetTarget(Era.MillenniumSelfTarget)
	e:SetOperation(Era.MillenniumSelfSummon)
	c:RegisterEffect(e)
end
function Era.MillenniumTrigger(c,id,operation,target,category,normal,mandatory,number)
	local e=Effect.CreateEffect(c)
	e:SetDescription(aux.Stringid(id,number or 0))
	e:SetType(EFFECT_TYPE_SINGLE+(mandatory and EFFECT_TYPE_TRIGGER_F or EFFECT_TYPE_TRIGGER_O))
	if not mandatory then e:SetProperty(EFFECT_FLAG_DELAY) end
	e:SetCode(EVENT_SPSUMMON_SUCCESS)
	e:SetCountLimit(1,id+(number or 0)*100000)
	if category then e:SetCategory(category) end
	if target then e:SetTarget(target) end
	e:SetOperation(operation)
	c:RegisterEffect(e)
	if normal then
		local n=e:Clone()
		n:SetCode(EVENT_SUMMON_SUCCESS)
		c:RegisterEffect(n)
	end
	return e
end
local function seminarMaterial(g)
	return g:IsExists(Card.IsLinkSetCard,1,nil,Era.SET_MILLENNIUM)
end
local function seminarCopy(c,tp,id)
	return c:IsCode(id) and c:IsCanBePlacedOnField(tp)
end
function Era.SeminarLink(c,id)
	c:EnableReviveLimit()
	aux.AddLinkProcedure(c,nil,2,c:GetLink(),seminarMaterial)
	local e=Effect.CreateEffect(c)
	e:SetDescription(aux.Stringid(id,id==6005 and 1 or 2))
	e:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e:SetProperty(EFFECT_FLAG_DELAY)
	e:SetCode(EVENT_BE_MATERIAL)
	e:SetCondition(function(e) return e:GetHandler():IsReason(REASON_LINK) end)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
			and Duel.IsExistingMatchingCard(seminarCopy,tp,LOCATION_GRAVE,0,1,nil,tp,id) end
	end)
	e:SetOperation(function(e,tp)
		Era.MillenniumSelectPlace(e,tp,LOCATION_GRAVE,seminarCopy,nil,1,id)
	end)
	if id==6005 then
		e:SetCountLimit(1,id+100000)
		local d=e:Clone()
		d:SetCode(EVENT_DESTROYED)
		d:SetCondition(function(e) return e:GetHandler():IsReason(REASON_BATTLE+REASON_EFFECT) end)
		d:SetCountLimit(1,id+300000)
		c:RegisterEffect(d)
	end
	c:RegisterEffect(e)
end

SET_DRAGONMAID_NIGHT=0xe1d --ドラゴンメイドの夜の (ERA Dragonmaid's Night sub-archetype)
SET_MAID=0xe1e --メイド (ERA Maid tag added by 39785)
SET_CYBER=0x93 --电子 (official OCG setcode)
SET_XYZDRAGON=0x2073 --超量龙 (official OCG setcode)
SET_ASHTRA=0x1e4 --艮神鬼 (official OCG setcode)
SET_PHANTOMBEAST=0x1b --幻兽 (official OCG setcode)
SET_IGNISTER=0x135 --@火灵天星 (official OCG setcode)
SET_FAIRYTAIL=0x1db --妖精传姬 (official OCG setcode)
SET_FIREWALL=0x18f --防火 (official OCG setcode)
SET_WITCHCRAFTER=0x128 --魔女术 (official OCG setcode)
SET_DOMINUS=0x1c6 --统王 (official OCG setcode)
SET_NUMBERC=0x1048 --混沌No. (official OCG setcode)
SET_CHRONOMALY=0x70 --先史遗产 (official OCG setcode)
SET_TOON=0x62 --卡通 (official OCG setcode)
SET_TRIREALMRIFT=0x1ed --异解△ (official OCG setcode)
SET_ENDYMION=0x12a --恩底弥翁 (official OCG setcode)
SET_GALAXYEYES=0x107b --银河眼 (official OCG setcode)
SET_PHOTON=0x55 --光子 (official OCG setcode)
SET_CHARMER=0xbf --灵使 (official OCG setcode)
SET_FAMILIARPOSSESSED=0x10c0 --凭依装着 (official OCG setcode)
SET_RAISEMOON=0x1ec --盈彩月夜 (official OCG setcode)
SET_ATLANTEAN=0x77 --海皇 (official OCG setcode)
SET_ABYSS=0x75 --深渊 (official OCG setcode)
SET_ADAMANCIPATOR=0x140 --魔救 (official OCG setcode)
SET_BLUEEYES=0xdd --青眼 (official OCG setcode)
SET_ANGELECHY=0x1e2 --具象天使 (official OCG setcode)
SET_PENGUIN=0x5a --企鹅 (official OCG setcode)
SET_ELEMENTALLORD=0x113 --灵神 (official OCG setcode)
SET_KURIBOH=0xa4 --栗子球 (official OCG setcode)
SET_THUNDERDRAGON=0x11c --雷龙 (official OCG setcode)
SET_REBELLION=0x13b --叛逆 (official OCG setcode)
SET_MERMAIL=0x74 --水精鳞 (official OCG setcode)
SET_ELDERENTITY=0xb7 --旧神 (official OCG setcode)
SET_ICEJADE=0x16c --冰水 (official OCG setcode)
SET_HIERATIC=0x69 --圣刻 (official OCG setcode)
SET_THEPHANTOMKNIGHTS=0x10db --幻影骑士团 (official OCG setcode)
SET_PHANTOMKNIGHTS=0xdb --幻影 (official OCG setcode)
SET_PENDULUM=0xf2 --灵摆 (official OCG setcode)
SET_RAIDRAPTOR=0xba --急袭猛禽 (official OCG setcode)
SET_PRIMITE=0x1b9 --原石 (official OCG setcode)
SET_YUMMY=0x1ca --味美喵 (official OCG setcode)
SET_ASSAULTBLACKWING=0x1033 --强袭黑羽 (official OCG setcode)
SET_INVOKED=0xf4 --召唤兽 (official OCG setcode)
SET_ROSE=0x123 --蔷薇 (official OCG setcode)
SET_NOBLEKNIGHT=0x107a --圣骑士 (official OCG setcode)
SET_ICEBARRIER=0x2f --冰结界 (official OCG setcode)
SET_EVOLZAR=0x504e --进化帝 (official OCG setcode)
SET_PSYFRAME=0xc1 --PSY骨架 (official OCG setcode)
SET_THEAGENT=0x44 --代行者 (official OCG setcode)
SET_CODETALKER=0x101 --码语者 (official OCG setcode)
SET_PROPHECY=0x6e --魔导 (official OCG setcode)
SET_DAEDALUS=0x1e5 --泰达路斯 (official OCG setcode)
SET_LSWARM=0xa --入魔 (official OCG setcode)
SET_GRAYDLE=0xd1 --灰篮 (official OCG setcode)
SET_FIREFORMATION=0x7c --炎舞 (official OCG setcode)
SET_ODDEYES=0x99 --异色眼 (official OCG setcode)
SET_BURNINGABYSS=0xb1 --彼岸 (official OCG setcode)
SET_SALAMANGREAT=0x119 --转生炎兽 (official OCG setcode)
SET_RANKUPMAGIC=0x95 --升阶魔法 (official OCG setcode)
SET_HYPERION=0x16f --许珀里翁 (official OCG setcode)
SET_WHITEAURA=0x1a7 --白斗气 (official OCG setcode)
SET_GALAXY=0x7b --银河 (official OCG setcode)
SET_ANCIENTWARRIORS=0x137 --战华 (official OCG setcode)
SET_TOPOLOGIC=0x16e --拓扑 (official OCG setcode)
SET_TELEPORT=0x1cc --瞬间移动 (official OCG setcode)
SET_PREDAPLANT=0x10f3 --捕食植物 (official OCG setcode)
SET_VAMPIRE=0x8e --吸血鬼 (official OCG setcode)
SET_STARDUST=0xa3 --星尘 (official OCG setcode)
SET_WARRIOR=0x66 --战士 (official OCG setcode)
SET_MARINCESS=0x12b --海晶少女 (official OCG setcode)
SET_AESIR=0x4b --极神 (official OCG setcode)
SET_RELINQUISHED=0x110 --纳祭 (official OCG setcode)
SET_RITUALBEASTULTI=0x40b5 --圣灵兽骑 (official OCG setcode)
SET_DOMINUSPURGEDOMINUS=0x31c6 --圣王的粉碎|统王 (official OCG setcode)
SET_WINTERRAVEN=0x1f1 --白鸦 (official OCG setcode)
SET_MORGANITE=0x1bb --魔瞳 (official OCG setcode)
SET_KNIGHTMARE=0x112 --幻崩 (official OCG setcode)
SET_ORCUST=0x11b --自奏圣乐 (official OCG setcode)
SET_UNCHAINED=0x130 --破械 (official OCG setcode)
SET_UNCHAINEDSOUL=0x1130 --破械神 (official OCG setcode)
SET_NUMBER=0x48 --No. (official OCG setcode)
SET_HARPIE=0x64 --鹰身 (official OCG setcode)
SET_FIREKING=0x81 --炎王 (official OCG setcode)
SET_FIREKINGAVATAR=0x1081 --炎王兽 (official OCG setcode)
SET_MAGISTUS=0x150 --大贤者 (official OCG setcode)
SET_ARCHFIEND=0x45 --恶魔 (official OCG setcode)
SET_HOLE=0x89 --洞 (official OCG setcode)
SET_MAGICIAN=0x98 --魔术师 (official OCG setcode)
SET_CHAOS=0xcf --混沌 (official OCG setcode)
SET_DREAMMIRROR=0x131 --梦魔镜 (official OCG setcode)
SET_BLACKLUSTERSOLDIER=0x10cf --混沌战士 (official OCG setcode)
SET_SACREDBEAST=0x1144 --三幻魔 (official OCG setcode)
SET_POLYMERIZATIONFUSION=0x46 --融合 (official OCG setcode)
SET_RADIANTTYPHOON=0x1d1 --绚岚 (official OCG setcode)
SET_AZAMINA=0x1bc --蓟花 (official OCG setcode)
SET_SHADDOLL=0x9d --影依 (official OCG setcode)
SET_SHADDOLL_ERA=0xe1c --ShadDOLL (ERA Shaddoll sub-archetype)
SET_ZEFRA=0xc4 --神数 (official OCG setcode)
SET_SCARECLAW=0x17a --恐吓爪牙族 (official OCG setcode)
SET_TEARLAMENTS=0x181 --珠泪哀歌族 (official OCG setcode)
SET_KASHTIRA=0x189 --俱舍怒威族 (official OCG setcode)
SET_HEART=0x1a0 --哈特 (official OCG setcode)
SET_SNAKEEYE=0x19c --蛇眼 (official OCG setcode)
SET_DIABELLSTAR=0x119b --迪亚贝尔斯塔尔 (official OCG setcode)

--Counters
COUNTER_SEED=0x1e01          --種カウンター (Seed Counter for Branded Seedbags)
COUNTER_APHRODISIAC=0x1e02   --媚薬カウンター (Aphrodisiac Counter)
COUNTER_MADMACHINE_CASTLE=0x1e03 --個別カウンター (MadMachine Prison Castle Counter)
COUNTER_CHIP=0x1e04          --チップカウンター (Chip Counter for 79674 Live☆Win Channel 777)
COUNTER_MAGIC_STONE=0x1e05   --魔石カウンター (Magic Stone Counter for 79530 E.R.A.ShadDOLL.Pulsate)
COUNTER_VOLTAGE=0x1e06       --ボルテージカウンター (Voltage Counter for 79545 E.R.ARG☆S-H.EroineStage)
COUNTER_PINZHEN=0x1e07       --個別カウンター (Pinzhen Counter for 59726 Pinzhen Talong)

--Flags for 99674 Double Up★Challenge permanent duel pass
ERA_FLAG_LIVEWIN_KISIKIL_PASS=0xe0e9
ERA_FLAG_LIVEWIN_LILLA_PASS=0xe0ea

--Flag for Branded Seedbag (種袋) Continuous Spells in S/T Zone
ERA_FLAG_SEEDBAG=0xe0e3
--Flags for Arousal (発情) on face-up monsters
ERA_FLAG_AROUSED=0xe0e5
ERA_FLAG_AROUSED_CAN_ATTACK=0xe0e6
ERA_FLAG_AROUSED_EFFECT=0xe0e7
EFFECT_ERA_AROUSED=0xe0eb
--Flag for MadMachine Punishment Cross (139911) in S/T Zone
ERA_FLAG_PUNISHMENT_CROSS=0xe0e8
--Flag for Awakened Lewd Dragonmaid Xyz (効追条達)
ERA_FLAG_DRAGONMAID_AWAKENED=0xe0ec
--Flag for Awakened ARG☆S-Victory Athlethes (stores 1st Xyz Material OriginCode)
ERA_FLAG_ARGOSTARS_AWAKENED=0xe0ed
SET_LABRYNTH=0x17e

--eraOCG races (Data/OcgCards/era_races.json). The card reader adds the races each one counts as, both ways.
RACE_SCALED_BEAST=0x4000000
RACE_ELEMENTAL=0x8000000
RACE_SEA_CREATURE=0x10000000
RACE_UNCONFIRMED=0x20000000
RACE_ALL=0x3fffffff

--Gender (same numbers as eraOCG2 and OcgEraCards.Gender*).
ERA_GENDER_NONE=0
ERA_GENDER_FEMALE=1
ERA_GENDER_MALE=2
ERA_GENDER_FUTANARI=3

--A gender change: single effect, value = ERA_GENDER_*; the newest one applies.
EFFECT_ERA_GENDER=0xe0e0
TYPE_ERA_TOKEN=0x20000000 -- Retains token identity and persists between zones.
function Era.IsEraMonsterToken(c)
	return (c:GetOriginalType() & TYPE_ERA_TOKEN)~=0
end

-- Normal tokens receive their printed effects from the summoner. They must
-- survive zone changes but be removed when another form replaces the card.
function Era.RegisterTokenEffect(token,e)
	local initializing=token:IsStatus(STATUS_INITIALIZING)
	token:SetStatus(STATUS_INITIALIZING,true)
	token:RegisterEffect(e,true)
	token:SetStatus(STATUS_INITIALIZING,initializing)
end
--The card a token or transformed monster stands for (its linked character): flag labels.
ERA_FLAG_ORIGIN_CODE=0xe0e1
ERA_FLAG_ART_HOST=0xe0f3 -- optional per-instance illustration group (QUERY_ERA_ART)
ERA_FLAG_ORIGIN_OWNER=0xe0e2
ERA_FLAG_COPIED_GENDER=0xe101
ERA_FLAG_ORIGIN_CODE_2=0xe0f5
ERA_FLAG_ORIGIN_OWNER_2=0xe0f6
--Flag set on a monster when a specific material summon event fired (eraOCG2 MZ_言発).
ERA_FLAG_MAT_EVENT=0xe0e4

--Pure Xyz Material Token (TYPE_TOKEN only; vanishes when detached or when the Xyz leaves the field).
ERA_XYZ_MATERIAL_TOKEN=100050
--Race slave tokens: 100050 + eraOCG race number (eraOCG2 TOKEN_TRANSFORM; persistent Normal Monsters).
ERA_SLAVE_TOKEN_BASE=100050
local ERA_RACE_NUMBER={
	{RACE_SPELLCASTER,1},{RACE_DRAGON,2},{RACE_ZOMBIE,3},{RACE_WARRIOR,4},{RACE_MACHINE,5},
	{RACE_BEAST+RACE_BEASTWARRIOR,6},{RACE_WINDBEAST,7},{RACE_SCALED_BEAST,8},{RACE_FIEND,9},{RACE_FAIRY,10},
	{RACE_INSECT,11},{RACE_ELEMENTAL,12},{RACE_PLANT,13},{RACE_PSYCHO,14},{RACE_CYBERSE,15},
}

---Original card code and owner a card stands for (tokens and transformed monsters keep their original).
function Era.OriginCode(c)
	if c:GetFlagEffect(ERA_FLAG_ORIGIN_CODE)>0 then return c:GetFlagEffectLabel(ERA_FLAG_ORIGIN_CODE) end
	return c:GetOriginalCode()
end
function Era.OriginOwner(c)
	if c:GetFlagEffect(ERA_FLAG_ORIGIN_OWNER)>0 then return c:GetFlagEffectLabel(ERA_FLAG_ORIGIN_OWNER) end
	return c:GetOwner()
end
function Era.OriginCode2(c)
	if c:GetFlagEffect(ERA_FLAG_ORIGIN_CODE_2)>0 then return c:GetFlagEffectLabel(ERA_FLAG_ORIGIN_CODE_2) end
	return 0
end
function Era.OriginOwner2(c)
	if c:GetFlagEffect(ERA_FLAG_ORIGIN_OWNER_2)>0 then return c:GetFlagEffectLabel(ERA_FLAG_ORIGIN_OWNER_2) end
	return c:GetOwner()
end
function Era.OriginCodes(c)
	local list={Era.OriginCode(c)}
	local c2=Era.OriginCode2(c)
	if c2>0 and c2~=list[1] then list[2]=c2 end
	return list
end
function Era.SetOrigin(c,code,owner,reset,copiedGender)
	local r=reset or 0
	-- Replacing the stored identity also ends a prior Soul Exchange and clears any secondary slot.
	c:ResetFlagEffect(ERA_FLAG_SOUL_SWAPPED)
	c:ResetFlagEffect(ERA_FLAG_ORIGIN_CODE)
	c:ResetFlagEffect(ERA_FLAG_ORIGIN_OWNER)
	c:ResetFlagEffect(ERA_FLAG_COPIED_GENDER)
	c:ResetFlagEffect(ERA_FLAG_ORIGIN_CODE_2)
	c:ResetFlagEffect(ERA_FLAG_ORIGIN_OWNER_2)
	c:RegisterFlagEffect(ERA_FLAG_ORIGIN_CODE,r,EFFECT_FLAG_CANNOT_DISABLE,1,code)
	c:RegisterFlagEffect(ERA_FLAG_ORIGIN_OWNER,r,EFFECT_FLAG_CANNOT_DISABLE,1,owner)
	if copiedGender~=nil then
		c:RegisterFlagEffect(ERA_FLAG_COPIED_GENDER,r,EFFECT_FLAG_CANNOT_DISABLE,1,copiedGender)
	end
end
function Era.SetSecondaryOrigin(c,code,owner,reset)
	local r=reset or 0
	c:ResetFlagEffect(ERA_FLAG_ORIGIN_CODE_2)
	c:ResetFlagEffect(ERA_FLAG_ORIGIN_OWNER_2)
	if code and code>0 then
		c:RegisterFlagEffect(ERA_FLAG_ORIGIN_CODE_2,r,EFFECT_FLAG_CANNOT_DISABLE,1,code)
		c:RegisterFlagEffect(ERA_FLAG_ORIGIN_OWNER_2,r,EFFECT_FLAG_CANNOT_DISABLE,1,owner or c:GetOwner())
	end
end
function Era.HasCharacter(code)
	return EraCharacterTable and EraCharacterTable[code]==true
end

---Stores a character (code, owner) inside card c (e.g. Princess Goblin / Diabell Riders).
---Persists across zones (field, GY, Banished, Extra Deck) until overwritten by another call.
function Era.SetStoredCharacter(c,source,code,owner,copiedGender)
	Era.SetOrigin(c,code,owner,nil,copiedGender)
	c:ResetEffect(EFFECT_CHANGE_CODE,RESET_CODE)
	local e=Effect.CreateEffect(source or c)
	e:SetType(EFFECT_TYPE_SINGLE)
	e:SetProperty(EFFECT_FLAG_SINGLE_RANGE+EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e:SetCode(EFFECT_CHANGE_CODE)
	e:SetRange(LOCATION_MZONE+LOCATION_SZONE+LOCATION_HAND+LOCATION_GRAVE+LOCATION_REMOVED+LOCATION_EXTRA+LOCATION_DECK)
	e:SetValue(code)
	e:SetReset(0)
	c:RegisterEffect(e,true)
end

-- Ɽꓤ. Bindings are physical cards, not tokens. They must survive both
-- changes of position but never carry over to a new stay on the field.
Era.Rogue={}
do
local R=Era.Rogue
local binding=59865
local serial=0
local fieldReset=RESET_EVENT+(RESETS_STANDARD-RESET_TURN_SET)+RESET_OVERLAY+RESET_MSCHANGE
local protection=EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE+EFFECT_FLAG_SET_AVAILABLE
function R.effect(c,kind,code,range,index,count)
	local e=Effect.CreateEffect(c)
	e:SetType(kind)
	if code then e:SetCode(code) end
	if range then e:SetRange(range) end
	if index then e:SetDescription(aux.Stringid(c:GetOriginalCode(),index)) end
	if count then e:SetCountLimit(1,count) end
	return e
end
function R.single(c,source,code,value,reset)
	local e=Effect.CreateEffect(source)
	e:SetType(EFFECT_TYPE_SINGLE)
	e:SetCode(code)
	e:SetProperty(protection)
	e:SetValue(value)
	e:SetReset(reset or fieldReset)
	c:RegisterEffect(e,true)
end
function R.rogue(c) return c:IsSetCard(SET_ROGUE) end
function R.master(c) return c:IsFaceup() and c:IsSetCard(SET_GRENDIOS) end
function R.unit(c)
	return c:IsFaceup() and c:IsType(TYPE_HYPERDIMENSION) and R.rogue(c) and not R.master(c)
end
function R.bound(c) return c:GetFlagEffect(binding)>0 and c:IsLocation(LOCATION_SZONE) end
function R.ready(c) return R.bound(c) and c:IsFaceup() and c:IsCanTurnSet() end
function R.locked(c) return R.bound(c) and c:IsFacedown() end
function R.count(tp,f) return Duel.GetMatchingGroupCount(f,tp,LOCATION_SZONE,0,nil) end
function R.lock(c,tp,min,max,silent)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SET)
	local g=Duel.SelectMatchingCard(tp,R.ready,tp,LOCATION_SZONE,0,min,max,nil)
	if #g==0 then return 0 end
	local n=Duel.ChangePosition(g,POS_FACEDOWN_DEFENSE)
	if not silent then
		for tc in aux.Next(g) do
			if tc:IsFacedown() then Era.Trigger(c,"lock",tc) end
		end
	end
	return n
end
function R.lockCost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return R.count(tp,R.ready)>0 end
	R.lock(e:GetHandler(),tp,1,1)
end
function R.handTrap(c)
	local h=R.effect(c,EFFECT_TYPE_SINGLE,EFFECT_TRAP_ACT_IN_HAND)
	h:SetCondition(function(_,tp) return R.count(tp,R.ready)>0 end)
	c:RegisterEffect(h)
end
function R.handCost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return not c:IsLocation(LOCATION_HAND) or R.count(tp,R.ready)>0 end
	if c:IsStatus(STATUS_ACT_FROM_HAND) then R.lock(c,tp,1,1) end
end
function R.take(tp,g)
	if #g==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local tc=g:Select(tp,1,1,nil):GetFirst()
	if tc and Duel.SendtoHand(tc,nil,REASON_EFFECT)>0 and tc:IsLocation(LOCATION_HAND) then
		Duel.ConfirmCards(1-tp,tc)
	end
end
function R.flip(c) return c:IsFaceup() and c:IsCanTurnSet() end
function R.restrict(c,tp)
	local e=R.effect(c,EFFECT_TYPE_FIELD,EFFECT_CANNOT_SPECIAL_SUMMON)
	e:SetProperty(EFFECT_FLAG_PLAYER_TARGET+EFFECT_FLAG_OATH)
	e:SetTargetRange(1,0)
	e:SetTarget(function(_,tc) return not R.rogue(tc) end)
	e:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(e,tp)
end
function R.canRestrict(tp)
	return Duel.GetCustomActivityCount(39895,tp,ACTIVITY_SPSUMMON)==0
end
function R.millable(c,cost)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c)
		and ((cost and c:IsAbleToGraveAsCost()) or (not cost and c:IsAbleToGrave()))
end
function R.mill(e,tp,cost)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local tc=Duel.SelectMatchingCard(tp,R.millable,tp,LOCATION_DECK+LOCATION_EXTRA,0,1,1,nil,cost):GetFirst()
	if not tc or Duel.SendtoGrave(tc,cost and REASON_COST or REASON_EFFECT)==0 or not tc:IsLocation(LOCATION_GRAVE) then return false end
	-- RESET_CHAIN expires before the GY trigger window. Block this card's
	-- own arrival trigger for this GY stay, leaving ignition effects legal.
	local block=R.effect(e:GetHandler(),EFFECT_TYPE_FIELD,EFFECT_CANNOT_ACTIVATE,LOCATION_GRAVE)
	block:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_PLAYER_TARGET)
	block:SetTargetRange(1,1)
	block:SetValue(function(_,re)
		return re:GetHandler()==tc and re:GetCode()==EVENT_TO_GRAVE and re:IsHasType(EFFECT_TYPE_SINGLE)
	end)
	block:SetReset(RESET_EVENT+RESETS_STANDARD)
	tc:RegisterEffect(block,true)
	return true
end
function R.starter(c,mill,operation)
	Duel.AddCustomActivityCounter(39895,ACTIVITY_SPSUMMON,R.rogue)
	local id=c:GetOriginalCode()
	local e=R.effect(c,EFFECT_TYPE_IGNITION,nil,mill and LOCATION_HAND or LOCATION_HAND+LOCATION_GRAVE,0,id)
	e:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e:SetCost(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return R.canRestrict(tp) and (not mill or Duel.IsExistingMatchingCard(R.millable,tp,LOCATION_DECK+LOCATION_EXTRA,0,1,nil,true)) end
		if mill then R.mill(e,tp,true) end
		R.restrict(c,tp)
	end)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and c:IsCanBeSpecialSummoned(e,0,tp,false,false) end
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,tp,c:GetLocation())
	end)
	e:SetOperation(function(e,tp)
		if c:IsRelateToEffect(e) and Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)>0 and operation then operation(e,tp) end
	end)
	c:RegisterEffect(e)
end
function R.materialTrigger(c,target,operation,cost)
	local e=R.effect(c,EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O,EVENT_TO_GRAVE,nil,1,c:GetOriginalCode()+100000)
	e:SetProperty(EFFECT_FLAG_DELAY)
	e:SetCategory(CATEGORY_TOHAND)
	if cost then e:SetCost(cost) end
	e:SetTarget(target)
	e:SetOperation(operation)
	c:RegisterEffect(e)
	-- Cards already attached cannot start chains. Grant the same once-per-name
	-- trigger to the Xyz monster for this summon only (as in Ragged Gloves).
	local f=R.effect(c,EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS,EVENT_BE_MATERIAL)
	f:SetProperty(EFFECT_FLAG_EVENT_PLAYER)
	f:SetCondition(function(_,tp,eg,ep,ev,re,r) return r&REASON_XYZ~=0 end)
	f:SetOperation(function()
		local xyz=c:GetReasonCard()
		if not xyz then return end
		local granted=e:Clone()
		granted:SetCode(EVENT_SPSUMMON_SUCCESS)
		granted:SetCondition(function() return xyz:IsSummonType(SUMMON_TYPE_XYZ) end)
		granted:SetReset(RESET_EVENT+RESETS_STANDARD)
		xyz:RegisterEffect(granted,true)
	end)
	c:RegisterEffect(f)
end
local function host(c)
	return c:IsType(TYPE_MONSTER) and not R.rogue(c) and Era.IsFemale(c) and not c:IsForbidden()
end
local function summonable(c,e,tp)
	return R.rogue(c) and c:IsType(TYPE_HYPERDIMENSION) and not c:IsSetCard(SET_GRENDIOS)
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
		and (c:IsLocation(LOCATION_EXTRA) and Duel.GetLocationCountFromEx(tp,tp,nil,c)>0
			or c:IsLocation(LOCATION_GRAVE) and Duel.GetLocationCount(tp,LOCATION_MZONE)>0)
end
local sources=LOCATION_DECK+LOCATION_HAND+LOCATION_GRAVE
function R.canBind(e,tp,opp,except)
	return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(host,tp,sources,opp and LOCATION_GRAVE or 0,1,except)
		and Duel.IsExistingMatchingCard(summonable,tp,LOCATION_EXTRA+LOCATION_GRAVE,0,1,nil,e,tp)
end
function R.bind(e,tp,opp)
	if not R.canBind(e,tp,opp) then return end
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
	local tc=Duel.SelectMatchingCard(tp,host,tp,sources,opp and LOCATION_GRAVE or 0,1,1,nil):GetFirst()
	if not tc or not Duel.MoveToField(tc,tp,tp,LOCATION_SZONE,POS_FACEUP,true) then return end
	serial=serial+1
	local key=serial
	tc:RegisterFlagEffect(binding,fieldReset,protection,1,key)
	R.single(tc,c,EFFECT_CHANGE_TYPE,TYPE_SPELL+TYPE_CONTINUOUS)
	if Duel.GetFlagEffect(tp,binding)>0 then
		for _,code in ipairs({EFFECT_DISABLE,EFFECT_DISABLE_EFFECT,EFFECT_INDESTRUCTABLE,EFFECT_CANNOT_BE_EFFECT_TARGET}) do
			R.single(tc,c,code,1)
		end
	end
	local id=c:GetOriginalCode()
	if id==59865 or id==99720 then Era.Trigger(c,"capture",tc)
	elseif id==79875 then
		local partner=Duel.GetFirstMatchingCard(R.unit,tp,LOCATION_MZONE,0,nil)
		if partner then Era.Trigger(c,"chain",tc,0,partner) end
	end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local sc=Duel.SelectMatchingCard(tp,summonable,tp,LOCATION_EXTRA+LOCATION_GRAVE,0,1,1,nil,e,tp):GetFirst()
	if not sc or not Duel.SpecialSummonStep(sc,0,tp,tp,false,false,POS_FACEUP) then return end
	-- The host is an additional name, never a replacement for Ɽꓤ.
	Era.SetOrigin(sc,Era.OriginCode(tc),Era.OriginOwner(tc),fieldReset)
	R.single(sc,c,EFFECT_ADD_CODE,tc:GetOriginalCode())
	if Duel.GetFlagEffect(tp,binding)>0 then
		-- A direct link survives flipping. A detached or re-bound card is a new binding.
		sc:RegisterFlagEffect(binding,fieldReset,protection,1,key)
		local link=R.effect(c,EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS,EVENT_ADJUST)
		link:SetOperation(function(effect)
			if tc:GetFlagEffectLabel(binding)~=key then effect:Reset()
			elseif sc:GetFlagEffectLabel(binding)~=key then
				effect:Reset()
				Duel.SendtoGrave(tc,REASON_EFFECT)
			end
		end)
		Duel.RegisterEffect(link,tp)
	end
	Duel.SpecialSummonComplete()
	Era.Trigger(c,"converted",tc)
end
function R.avatar(c,filter)
	local extra=R.effect(c,EFFECT_TYPE_SINGLE,EFFECT_ADD_CODE,LOCATION_MZONE)
	extra:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_SINGLE_RANGE)
	extra:SetCondition(function() return Era.DuelistCode(c:GetControler())>0 end)
	extra:SetValue(function() return Era.DuelistCode(c:GetControler()) end)
	c:RegisterEffect(extra)
	local e=R.effect(c,EFFECT_TYPE_SINGLE,EFFECT_CANNOT_BE_EFFECT_TARGET,LOCATION_MZONE)
	e:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e:SetCondition(function() return Duel.IsExistingMatchingCard(filter,c:GetControler(),LOCATION_MZONE,0,1,c) end)
	-- The controller's Edict may select its own protected GⱤꓤendios.
	e:SetValue(function(_,re,rp)
		return rp~=c:GetControler() or re:GetHandler():GetOriginalCode()~=99721
	end)
	c:RegisterEffect(e)
end
end

---Gender: linked character's gender at duel start (EraGenderTable, generated by the host), then card effects.
function Era.BaseGender(c)
	local copied=c:GetFlagEffectLabel(ERA_FLAG_COPIED_GENDER)
	if copied~=nil then return copied end
	local code=Era.OriginCode(c)
	local g=EraOpponentGenderTable and Era.OriginOwner(c)~=EraMasterPlayer and EraOpponentGenderTable[code]
	if not g then g=EraGenderTable and EraGenderTable[code] end
	if g then return g end
	if c:IsOriginalSetCard(SET_SLAVE) then return ERA_GENDER_FEMALE end
	return ERA_GENDER_NONE
end
function Era.Gender(c)
	local g=Era.BaseGender(c)
	for _,e in ipairs({c:IsHasEffect(EFFECT_ERA_GENDER)}) do
		local v=e:GetValue()
		if type(v)=="function" then v=v(e,c) end
		g=v
	end
	return g
end
function Era.IsFemale(c)
	local g=Era.Gender(c)
	return g==ERA_GENDER_FEMALE or g==ERA_GENDER_FUTANARI
end

-- Capture before moving the source. The snapshot becomes this copy's base
-- gender, so later modifiers affect each physical instance independently.
function Era.CopyIdentity(c)
	return Era.OriginCode(c),Era.OriginOwner(c),Era.Gender(c)
end
function Era.CreateCardCopy(tp,code,origin,owner,gender)
	local copy=Duel.CreateToken(tp,code)
	if copy then Era.SetOrigin(copy,origin,owner,nil,gender) end
	return copy
end

-- Card userdata is registered once per physical card. Field IDs, codes and owners
-- can all change. Only deterministic duel processing may allocate an ID.
local instanceIds,nextInstanceId={},0
local function instanceId(c)
	if not instanceIds[c] then
		nextInstanceId=nextInstanceId+1
		instanceIds[c]=nextInstanceId
	end
	return instanceIds[c]
end

-- Use existing card flags and control effects so their own resets govern duration.
-- Other scripts may use Era.SetStatus(c, ERA_FLAG_NAKED, reset) etc.
ERA_FLAG_RESTRAINED=0xe0ee
ERA_FLAG_MIND_CONTROLLED=0xe0ef
ERA_FLAG_NAKED=0xe0f0
ERA_FLAG_NO_PANTIES=0xe0f1
ERA_FLAG_SOUL_SWAPPED=0xe0f2
function Era.SetStatus(c,flag,reset)
	c:RegisterFlagEffect(flag,reset or RESET_EVENT+RESETS_STANDARD,EFFECT_FLAG_CANNOT_DISABLE,1)
end

-- 接可 is a permission separate from arousal. Multiple grants coexist.
EFFECT_ERA_TOUCH=0xe0f4
function Era.GrantTouch(tc,untilEnd,condition)
	if not tc or not tc:IsFaceup() or not tc:IsLocation(LOCATION_MZONE) then return end
	local e=Effect.CreateEffect(tc)
	e:SetType(EFFECT_TYPE_SINGLE)
	e:SetCode(EFFECT_ERA_TOUCH)
	e:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	e:SetReset(RESET_EVENT+RESETS_STANDARD+(untilEnd and RESET_PHASE+PHASE_END or 0))
	if condition then e:SetCondition(condition) end
	tc:RegisterEffect(e,true)
	instanceId(tc)
end

-- Assign physical IDs in deterministic field order, never when a UI query
-- happens to inspect an aura or an equipped card. Only decks using those
-- continuous effects need this listener.
local touchAdjust
local function assignTouchIds()
	for p=0,1 do
		for _,zone in ipairs({LOCATION_MZONE,LOCATION_SZONE}) do
			for i=0,zone==LOCATION_MZONE and 6 or 4 do
				local tc=Duel.GetFieldCard(p,zone,i)
				if tc and not instanceIds[tc] and tc:IsFaceup() and tc:IsHasEffect(EFFECT_ERA_TOUCH) then
					instanceId(tc)
				end
			end
		end
	end
end
-- 97.デュエルUI関連（盤面） L2626/2679/2712 and CARD_REACTION_EFFECT.
-- Both fields react on phase transitions, not on every adjustment or summon.
function Era.BeastKnightReaction(c,condition)
	for _,phase in ipairs({PHASE_BATTLE_START,PHASE_MAIN2,PHASE_END}) do
		local e=Effect.CreateEffect(c)
		e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
		e:SetCode(EVENT_PHASE_START+phase)
		e:SetRange(LOCATION_MZONE)
		e:SetCondition(condition)
		e:SetOperation(function(e)
			local knight=e:GetHandler()
			Era.Trigger(knight,"reaction",knight,0,knight)
		end)
		c:RegisterEffect(e)
	end
	-- 59791/59794 mandatory turn end, including temporary arousal from 59790/59793.
	local finish=Effect.CreateEffect(c)
	finish:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	finish:SetCode(EVENT_PHASE+PHASE_END)
	finish:SetRange(LOCATION_MZONE)
	finish:SetCountLimit(1)
	finish:SetCondition(function(e) return Era.IsAroused(e:GetHandler()) end)
	finish:SetOperation(function(e)
		local knight=e:GetHandler()
		Era.Trigger(knight,"endPhase",knight,0,knight)
	end)
	c:RegisterEffect(finish)
end

function Era.ContinuousTouch(c,base)
	local e=base and base:Clone() or Effect.CreateEffect(c)
	if not base then e:SetType(EFFECT_TYPE_EQUIP) end
	e:SetCode(EFFECT_ERA_TOUCH)
	e:SetValue(1)
	c:RegisterEffect(e)
	if touchAdjust then return end
	touchAdjust=Effect.GlobalEffect()
	touchAdjust:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	touchAdjust:SetCode(EVENT_ADJUST)
	touchAdjust:SetOperation(assignTouchIds)
	Duel.RegisterEffect(touchAdjust,0)
end
local mindControlSources={[39610]=true,[39651]=true,[79610]=true,[79655]=true,[99601]=true,
	[4031928]=true,[87910978]=true,[37520316]=true,[99730]=true}
local charmSources={[39611]=true,[39660]=true,[79620]=true}
local awakeningByCode={[6033]=true,[42104]=true,[59784]=true,
	[42741437]=true,[78135071]=true,[41524885]=true,[5530780]=true}
local function controllingSource(c)
	-- Match the core's refresh_control_status: only the last applicable effect wins.
	local effect=select(-1,c:IsHasEffect(EFFECT_SET_CONTROL))
	if not effect then return nil end
	local owner=effect:GetOwner()
	if not owner then return nil end
	local code=owner:GetOriginalCode()
	if (mindControlSources[code] or charmSources[code]) and effect:GetValue()==c:GetControler() then
		return code
	end
end
-- Continuous auras must also affect later summons, and clear when their source stops applying.
local function affectedBy(c,effectCode,source)
	for _,effect in ipairs({c:IsHasEffect(effectCode)}) do
		local owner=effect:GetOwner()
		if owner and owner:GetOriginalCode()==source then return true end
	end
	return false
end
local function cardState(c)
	local printed=c:GetOriginalCode()
	local controller=controllingSource(c)
	-- Status mask shared with Unity. The low byte of the wire value is gender.
	local status=0
	if c:GetFlagEffect(99602)>0 then status=status|1 end
	if c:GetFlagEffect(ERA_FLAG_RESTRAINED)>0 or c:GetFlagEffect(99608)>0 then status=status|2 end
	if c:GetFlagEffect(ERA_FLAG_MIND_CONTROLLED)>0 or mindControlSources[controller] then status=status|4 end
	if c:GetFlagEffect(ERA_FLAG_NAKED)>0 then status=status|8
	elseif c:GetFlagEffect(ERA_FLAG_NO_PANTIES)>0 or affectedBy(c,EFFECT_CANNOT_ATTACK,79630) then status=status|1024 end
	if Era.IsAroused(c) then status=status|16 end
	if c:GetFlagEffect(ERA_FLAG_ORIGIN_CODE)>0 and Era.OriginCode(c)~=printed then status=status|32 end
	if c:GetFlagEffect(ERA_FLAG_ARGOSTARS_AWAKENED)>0 or Era.IsDragonmaidAwakened(c)
		or (printed>=39891 and printed<=39894 and c:GetFlagEffect(39891)>0)
		or (awakeningByCode[printed] and c:GetFlagEffect(printed)>0) then status=status|64 end
	if c:GetFlagEffect(ERA_FLAG_SOUL_SWAPPED)>0 then status=status|128 end
	if c:GetFlagEffect(99650)>0 then status=status|256 end
	if c:IsCode(179530) then status=status|512|2 end
	if c:GetFlagEffect(ERA_FLAG_PUNISHMENT_CROSS)>0 then status=status|2048|2 end
	if Era.IsSeedbag(c) then status=status|4096 end
	if affectedBy(c,EFFECT_CANNOT_TRIGGER,79631) then status=status|8192 end
	if charmSources[controller] then status=status|32768 end
	return Era.Gender(c)|(status<<8)
end

local function recordCard(record,role,c,serial,code)
	local printed=c:GetOriginalCode()
	-- Keep five fields and the existing low 24 bits. A zero owner field denotes older records.
	local owner=Era.OriginOwner(c)
	local ownership=(owner==0 or owner==1) and ((owner+1)<<24) or 0
	record(role,code or Era.OriginCode(c),serial,cardState(c)|ownership,printed)
	-- Provider records immediately follow their recipient in both directions.
	if c:GetEquipCount()>0 then
		for ec in aux.Next(c:GetEquipGroup()) do
			if ec:IsFaceup() then record(-3,ec:GetOriginalCode(),serial,0,printed) end
		end
	end
	local host=c:GetEquipTarget()
	if host and c:IsFaceup() and (c:GetOriginalType()&TYPE_MONSTER)~=0 then
		record(-4,host:GetOriginalCode(),serial,0,printed)
	end
end
local function touchRecord(role,code,serial,state,printed)
	Debug.Message("era_touch:"..role..","..code..","..serial..","..state..","..printed)
end
function Era.TouchSnapshot(c)
	if c and instanceIds[c] and c:IsFaceup() and c:IsLocation(LOCATION_ONFIELD) and c:IsHasEffect(EFFECT_ERA_TOUCH) then
		recordCard(touchRecord,0,c,instanceIds[c])
	end
end

-- Stage.Notify carries at most 32 integers. Send six whole records at a time
-- immediately before the unchanged duel event. Roles are 0 source, 1..n targets,
-- -1/-2 field monsters by core seat. Synthetic characters have no physical record.
function Era.NotifyCards(tp,source,targets,sourceCode)
	local key,params="era:cards",{}
	local function flush()
		Stage.Notify(key,tp,table.unpack(params))
		key,params="era:cards+",{}
	end
	local function record(role,code,serial,state,printed)
		if #params==30 then flush() end
		local i=#params
		params[i+1],params[i+2],params[i+3]=role,code,serial
		params[i+4],params[i+5]=state,printed
	end
	local function add(role,c)
		if not c then return end
		recordCard(record,role,c,instanceId(c),c==source and sourceCode)
	end
	add(0,source)
	if targets then
		for i,tc in ipairs(targets) do add(i,tc) end
	end
	for p=0,1 do
		for seq=0,6 do add(-1-p,Duel.GetFieldCard(p,LOCATION_MZONE,seq)) end
	end
	flush()
end
function Era.IsMale(c)
	return Era.Gender(c)==ERA_GENDER_MALE
end
function Era.HasPenis(c)
	local g=Era.Gender(c)
	return g==ERA_GENDER_MALE or g==ERA_GENDER_FUTANARI
end
---Changes a card's gender (reset: RESET_* flags, nil = while the card stays where it is).
function Era.SetGender(c,source,gender,reset)
	local e=Effect.CreateEffect(source)
	e:SetType(EFFECT_TYPE_SINGLE)
	e:SetCode(EFFECT_ERA_GENDER)
	e:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	e:SetValue(gender)
	e:SetReset(reset or RESET_EVENT+RESETS_STANDARD)
	c:RegisterEffect(e)
	return e
end
--Common filters
function Era.FemaleFilter(c) return c:IsFaceup() and Era.IsFemale(c) end
function Era.MaleFilter(c) return c:IsFaceup() and Era.IsMale(c) end
function Era.IsGoblin(c) return c:IsSetCard(SET_GOBLIN) end

--ERA tags authored in Data/Cards/**/*.json are merged into ygopro-core's setcode[16] via Data/OcgCards/era_archetypes.json.
function Era.IsVirtuousMaiden(c) return c:IsSetCard(SET_VIRTUOUS_MAIDEN) end
function Era.IsFleurdelis(c) return c:IsSetCard(SET_FLEURDELIS) end
function Era.IsQuem(c) return c:IsSetCard(SET_QUEM) end
function Era.IsAluber(c) return c:IsSetCard(SET_ALUBER) end
function Era.IsSeedbag(c)
	return c:IsLocation(LOCATION_SZONE) and c:IsFaceup() and c:GetFlagEffect(ERA_FLAG_SEEDBAG)>0
end

-- Orc (39920–39923, 79895–79896). The ERB distinguishes the battlefield
-- (monster zones) from the back row. Never inspect a hidden monster's gender.
Era.Orc={}
do
local O=Era.Orc
function O.monster(c)
	return c:IsSetCard(SET_ORC) and c:IsType(TYPE_MONSTER)
end
function O.searchable(c)
	return O.monster(c) and c:IsAbleToHand()
end
-- Pass a dedicated procedure to both core calls. This waives tributes only
-- during the resolving effect, even when a monster's Level has been raised.
function O.summonProcedure(c)
	local proc=Effect.CreateEffect(c)
	proc:SetType(EFFECT_TYPE_SINGLE)
	proc:SetCode(EFFECT_SUMMON_PROC)
	proc:SetCondition(function(e,tc,min)
		return not tc or (min==0 and Duel.GetLocationCount(tc:GetControler(),LOCATION_MZONE)>0)
	end)
	return proc
end
function O.summonable(tc,proc)
	return O.monster(tc) and tc:IsSummonable(true,proc)
end
function O.summon(e,tp,filter)
	local proc=e:GetLabelObject()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SUMMON)
	local tc=Duel.SelectMatchingCard(tp,filter,tp,LOCATION_HAND,0,1,1,nil,proc):GetFirst()
	if tc then Duel.Summon(tp,tc,true,proc) end
end
function O.opponentFemale(tp)
	return Duel.IsExistingMatchingCard(Era.FemaleFilter,tp,0,LOCATION_MZONE+LOCATION_GRAVE,1,nil)
end
function O.battle(e,tp)
	local c=e:GetHandler()
	local tc=c:GetBattleTarget()
	if tc and tc:IsPreviousControler(1-tp) and Era.IsFemale(tc) then
		Era.Trigger(c,"battle",tc,0,c,tp)
	end
end
function O.battleReaction(c)
	-- Post-battle narration does not create a new chain link.
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e:SetCode(EVENT_BATTLE_DESTROYING)
	e:SetOperation(O.battle)
	c:RegisterEffect(e)
end
local function recruitable(c,e,tp,code)
	return O.monster(c) and not c:IsCode(code) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function O.recruit(e,tp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,recruitable,tp,LOCATION_DECK,0,1,1,nil,e,tp,e:GetHandler():GetOriginalCode())
	if #g>0 then Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP) end
end
function O.mainDeck(c,id)
	O.battleReaction(c)
	local lock=Effect.CreateEffect(c)
	lock:SetType(EFFECT_TYPE_SINGLE)
	lock:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	lock:SetRange(LOCATION_MZONE)
	lock:SetCode(EFFECT_CANNOT_ATTACK)
	lock:SetCondition(function(e) return not O.opponentFemale(e:GetHandlerPlayer()) end)
	c:RegisterEffect(lock)
	-- JP 39922 explicitly exempts effect ④ from the shared per-name limit.
	local recruit=Effect.CreateEffect(c)
	recruit:SetDescription(aux.Stringid(id,id==39922 and 3 or 2))
	recruit:SetCategory(CATEGORY_SPECIAL_SUMMON)
	recruit:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	recruit:SetProperty(EFFECT_FLAG_DELAY)
	recruit:SetCode(EVENT_TO_GRAVE)
	recruit:SetCondition(function(e) return e:GetHandler():IsReason(REASON_DESTROY) end)
	if id~=39922 then recruit:SetCountLimit(1,id+100000) end
	recruit:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
			and Duel.IsExistingMatchingCard(recruitable,tp,LOCATION_DECK,0,1,nil,e,tp,id) end
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_DECK)
	end)
	recruit:SetOperation(O.recruit)
	c:RegisterEffect(recruit)
end
end
function Era.IsSister(c)
	return c:IsSetCard(SET_EXOSISTER) or c:IsSetCard(SET_CRYSISTER) or c:IsSetCard(SET_CATHARSISTER)
end
function Era.IsSisterElis(c) return c:IsSetCard(SET_SISTER_ELIS) end
function Era.IsSisterStella(c) return c:IsSetCard(SET_SISTER_STELLA) end
function Era.IsSisterSophia(c) return c:IsSetCard(SET_SISTER_SOPHIA) end
function Era.IsSisterIrene(c) return c:IsSetCard(SET_SISTER_IRENE) end
function Era.IsSisterMartha(c) return c:IsSetCard(SET_SISTER_MARTHA) end
function Era.IsEvilSpiritMonsterST(c) return c:IsCode(79780,99780) end
---Grants the awakened ("Exosister material") flag on an OCG/Original Exosister Xyz without overriding its Lua script.
function Era.AwakenExosister(sc)
	if not sc then return end
	local code=sc:GetOriginalCode()
	if code==42741437 or code==78135071 or code==41524885 or code==5530780 then
		sc:RegisterFlagEffect(code,RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END,0,1)
	elseif code==42104 then
		sc:RegisterFlagEffect(code,RESET_EVENT+RESETS_STANDARD,0,1)
	end
end
---Picks a Male Evil Spirit or Male Fiend controlled by tp (falling back to GY, then fallback) as event doer.
function Era.EvilSpiritDoer(tp,fallback)
	local g=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and tc:IsSetCard(SET_EVIL_SPIRIT) and Era.IsMale(tc) end,tp,LOCATION_MZONE,0,nil)
	if #g>0 then return g:GetFirst() end
	g=Duel.GetMatchingGroup(function(tc) return tc:IsSetCard(SET_EVIL_SPIRIT) and Era.IsMale(tc) end,tp,LOCATION_GRAVE+LOCATION_SZONE,0,nil)
	if #g>0 then return g:GetFirst() end
	return fallback
end

---Notifies Unity that player tp obtained opponent's card tc (eraOCG2 ownership rewrite narration + future collection stub).
function Era.NotifyObtainCard(tp,tc)
	if not tc then return end
	local code=Era.OriginCode(tc)
	local owner=Era.OriginOwner(tc)
	Era.NotifyCards(tp,tc,{tc})
	Stage.Notify("duel:0:obtain_card",tp,code,0,1,owner,code)
end

---Ownership rewrite (持ち主を自分に書き換える): when tc is owned by opponent, banishes opponent's original card
---face-down, creates a copy owned by tp preserving original character identity, and notifies Unity ("obtain_card").
---Returns the new copy (or tc itself if already owned by tp).
function Era.StealOwnership(tp,tc)
	if not tc then return nil end
	if tc:GetOwner()==tp then return tc end
	local code=tc:GetOriginalCode()
	local origCode,origOwner,gender=Era.CopyIdentity(tc)
	if Duel.Remove(tc,POS_FACEDOWN,REASON_RULE)==0 then return nil end
	local copy=Era.CreateCardCopy(tp,code,origCode,origOwner,gender)
	Era.NotifyObtainCard(tp,tc)
	return copy
end

---Picks a Male Goblin controlled by tp (falling back to GY, then any face-up Goblin) to act as event doer.
function Era.GoblinDoer(tp,fallback)
	local g=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and Era.IsGoblin(tc) and Era.IsMale(tc) end,tp,LOCATION_MZONE,0,nil)
	if #g>0 then return g:GetFirst() end
	g=Duel.GetMatchingGroup(function(tc) return Era.IsGoblin(tc) and Era.IsMale(tc) end,tp,LOCATION_GRAVE,0,nil)
	if #g>0 then return g:GetFirst() end
	g=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and Era.IsGoblin(tc) end,tp,LOCATION_MZONE,0,nil)
	if #g>0 then return g:GetFirst() end
	return fallback
end

---Picks a face-up MadMachine monster controlled by tp (falling back to GY, then fallback) to act as event doer,
---skipping any card whose OriginCode matches `exclude` so two-actor sex events never self-pair.
function Era.MadMachineDoer(tp,fallback,exclude)
	local exCode=exclude and Era.OriginCode(exclude) or 0
	local function ok(tc) return exCode==0 or Era.OriginCode(tc)~=exCode end
	local g=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and tc:IsSetCard(SET_MAD_MACHINE) and ok(tc) end,tp,LOCATION_MZONE,0,nil)
	if #g>0 then return g:GetFirst() end
	g=Duel.GetMatchingGroup(function(tc) return tc:IsSetCard(SET_MAD_MACHINE) and tc:IsType(TYPE_MONSTER) and ok(tc) end,tp,LOCATION_GRAVE,0,nil)
	if #g>0 then return g:GetFirst() end
	return fallback
end

---Picks a face-up A-Sky Striker Ace monster controlled by tp (preferring Azalea, then any A-Sky Striker Ace, then GY/fallback)
---to act as event doer, skipping any card whose OriginCode matches `exclude` so two-actor sex events never self-pair.
function Era.ASkyStrikerDoer(tp,fallback,exclude)
	local exCode=exclude and Era.OriginCode(exclude) or 0
	local function ok(tc) return exCode==0 or Era.OriginCode(tc)~=exCode end
	local g=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and tc:IsSetCard(SET_AZALEA) and ok(tc) end,tp,LOCATION_MZONE,0,nil)
	if #g>0 then return g:GetFirst() end
	g=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and tc:IsSetCard(SET_A_SKY_STRIKER_ACE) and ok(tc) end,tp,LOCATION_MZONE,0,nil)
	if #g>0 then return g:GetFirst() end
	g=Duel.GetMatchingGroup(function(tc) return tc:IsSetCard(SET_A_SKY_STRIKER_ACE) and tc:IsType(TYPE_MONSTER) and ok(tc) end,tp,LOCATION_GRAVE,0,nil)
	if #g>0 then return g:GetFirst() end
	return fallback
end

---Returns the duelist's card code for core player tp (0 if dummy / unbound).
function Era.DuelistCode(tp)
	return (EraDuelistCode and EraDuelistCode[tp]) or 0
end

-- Character changes between replies update the base stats, leaving ordinary duel modifiers intact.
function Era.UpdateDuelist(tp,attack,level,gender,eligible)
	local code=Era.DuelistCode(tp)
	if code<=0 then return end
	EraGenderTable[code]=gender
	EraDuelistAttack[tp]=eligible and attack or nil
	Era._duelistStats=Era._duelistStats or {}
	local state=Era._duelistStats[code]
	if state then
		state.attack=attack
		state.level=level
		return
	end
	state={attack=attack,level=level}
	Era._duelistStats[code]=state
	local e=Effect.GlobalEffect()
	e:SetType(EFFECT_TYPE_FIELD)
	e:SetCode(EFFECT_SET_BASE_ATTACK)
	e:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_IGNORE_IMMUNE)
	local zones=LOCATION_MZONE+LOCATION_SZONE+LOCATION_HAND+LOCATION_GRAVE+LOCATION_REMOVED+LOCATION_EXTRA+LOCATION_DECK
	e:SetTargetRange(zones,zones)
	e:SetTarget(function(_,c) return c:GetOriginalCode()==code end)
	e:SetValue(function() return state.attack end)
	Duel.RegisterEffect(e,tp)
	local lv=e:Clone()
	lv:SetCode(EFFECT_UPDATE_LEVEL)
	lv:SetValue(function(_,c) return state.level-c:GetOriginalLevel() end)
	Duel.RegisterEffect(lv,tp)
end

---True when core player tp's opponent is a valid (non-dummy) female or futanari duelist.
function Era.IsFemaleOpponentDuelist(tp)
	local code=Era.DuelistCode(1-tp)
	if code<=0 then return false end
	local g=EraGenderTable and EraGenderTable[code]
	return g==ERA_GENDER_FEMALE or g==ERA_GENDER_FUTANARI
end

---EraShadDOLL helpers
function Era.IsShadDOLL(c) return c:IsSetCard(SET_SHADDOLL_ERA) or c:IsCode(179530) end
function Era.ShadDOLLDoer(tp,fallback,exclude)
	local exCode=exclude and Era.OriginCode(exclude) or 0
	local function ok(tc) return exCode==0 or Era.OriginCode(tc)~=exCode end
	local g=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and tc:IsSetCard(SET_SHADDOLL_ERA) and Era.IsFemale(tc) and ok(tc) end,tp,LOCATION_MZONE,0,nil)
	if #g>0 then return g:GetFirst() end
	g=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and tc:IsSetCard(SET_SHADDOLL) and Era.IsFemale(tc) and ok(tc) end,tp,LOCATION_MZONE,0,nil)
	if #g>0 then return g:GetFirst() end
	return fallback
end

---Arousal (発情) state on face-up monsters.
---Leaving the Monster Zone or flipping face-down clears the flag; Unity syncs Lust status from arousal_set / arousal_clear.
function Era.IsAroused(c)
	return c and c:IsFaceup() and c:IsLocation(LOCATION_MZONE)
		and (c:GetFlagEffect(ERA_FLAG_AROUSED)>0 or c:IsHasEffect(EFFECT_ERA_AROUSED))
end

function Era.SetAroused(c,source,reset,canAttack,doer)
	if not c or not c:IsFaceup() or not c:IsLocation(LOCATION_MZONE) then return false end
	local r=reset or (RESET_EVENT+RESETS_STANDARD)
	c:RegisterFlagEffect(ERA_FLAG_AROUSED,r,EFFECT_FLAG_CLIENT_HINT,1,0,0)
	if canAttack then
		c:RegisterFlagEffect(ERA_FLAG_AROUSED_CAN_ATTACK,r,0,1)
	end
	if c:GetFlagEffect(ERA_FLAG_AROUSED_EFFECT)==0 then
		c:RegisterFlagEffect(ERA_FLAG_AROUSED_EFFECT,RESET_EVENT+RESETS_STANDARD,0,1)
		local e=Effect.CreateEffect(source or c)
		e:SetType(EFFECT_TYPE_SINGLE)
		e:SetCode(EFFECT_CANNOT_ATTACK)
		e:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		e:SetCondition(function(eff)
			local tc=eff:GetHandler()
			return Era.IsAroused(tc)
				and tc:GetFlagEffect(ERA_FLAG_AROUSED_CAN_ATTACK)==0
				and not tc:IsHasEffect(EFFECT_MUST_ATTACK)
		end)
		e:SetReset(RESET_EVENT+RESETS_STANDARD)
		c:RegisterEffect(e,true)
	end
	Era._arousedCards=Era._arousedCards or {}
	local code=Era.OriginCode(c)
	Era._arousedCards[instanceId(c)]={card=c,code=code,owner=Era.OriginOwner(c)}
	local src=doer or source or c
	Era.NotifyCards(c:GetControler(),src,{c})
	Stage.Notify("duel:0:arousal_set",c:GetControler(),Era.OriginCode(src),0,1,Era.OriginOwner(c),code)
	return true
end

function Era.SyncArousalClear()
	if not Era._arousedCards then return end
	for i=1,nextInstanceId do
		local entry=Era._arousedCards[i]
		if entry and not Era.IsAroused(entry.card) then
			Era._arousedCards[i]=nil
			Era.NotifyCards(entry.owner,entry.card,{entry.card})
			Stage.Notify("duel:0:arousal_clear",entry.owner,entry.code,0,1,entry.owner,entry.code)
		end
	end
end

---Adds Aphrodisiac Counter(s) (媚薬カウンター) to face-up card c and fires a narrated event.
function Era.AddAphrodisiacCounter(c,source,count,doer)
	if not c or not c:IsFaceup() or not c:IsOnField() then return false end
	local n=count or 1
	if n<=0 then return false end
	c:EnableCounterPermit(COUNTER_APHRODISIAC,LOCATION_ONFIELD)
	if not c:AddCounter(COUNTER_APHRODISIAC,n) then return false end
	local src=doer or source or c
	Era.NotifyCards(c:GetControler(),src,{c})
	Stage.Notify("duel:0:aphrodisiac_counter",c:GetControler(),Era.OriginCode(src),c:GetCounter(COUNTER_APHRODISIAC),1,Era.OriginOwner(c),Era.OriginCode(c))
	return true
end

function Era.IsMadMachine(c) return c:IsSetCard(SET_MAD_MACHINE) end
function Era.IsGendered(c) return Era.Gender(c)~=ERA_GENDER_NONE end

---Prevents c from being used as Fusion/Synchro/Xyz/Link material.
function Era.CannotBeMaterial(c,source,reset)
	local r=reset or (RESET_EVENT+RESETS_STANDARD)
	for _,code in ipairs({EFFECT_CANNOT_BE_FUSION_MATERIAL,EFFECT_CANNOT_BE_SYNCHRO_MATERIAL,EFFECT_CANNOT_BE_XYZ_MATERIAL,EFFECT_CANNOT_BE_LINK_MATERIAL}) do
		local e=Effect.CreateEffect(source or c)
		e:SetType(EFFECT_TYPE_SINGLE)
		e:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
		e:SetCode(code)
		e:SetValue(1)
		e:SetReset(r)
		c:RegisterEffect(e,true)
	end
end

---Restricts tp's Extra Deck Special Summons to MadMachine monsters until end of turn.
function Era.RestrictExtraToMadMachine(c,tp)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_FIELD)
	e:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
	e:SetTargetRange(1,0)
	e:SetTarget(function(e,sc) return sc:IsLocation(LOCATION_EXTRA) and not sc:IsSetCard(SET_MAD_MACHINE) end)
	e:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(e,tp)
end

-- Mind Control. The controller, not the physical owner of a copy, uses it.
Era.MC={}
do
	local M=Era.MC
	M.standard={79840,79841,79842,79843,79844,79845,79846,79847,79848}
	M.service={79853,79854,79855,79857}
	M.cube={79843,79844,79845,79846,79847,79853,79854,79855,79857}
	function M.create(p,loc,n,pool,source)
		local g=Group.CreateGroup()
		for i=1,n do
			local code=type(pool)=="number" and pool or pool[Duel.GetRandomNumber(1,#pool)]
			if source then g:AddCard(Era.CreateCardCopy(p,code,Era.CopyIdentity(source)))
			else g:AddCard(Duel.CreateToken(p,code)) end
		end
		if #g==0 then return g end
		if loc==LOCATION_HAND then Duel.SendtoHand(g,p,REASON_EFFECT)
		elseif loc==LOCATION_GRAVE then Duel.SendtoGrave(g,REASON_EFFECT)
		else Duel.SendtoDeck(g,p,SEQ_DECKSHUFFLE,REASON_EFFECT) end
		return g
	end
	function M.is(c) return c:IsSetCard(SET_MC) end
	function M.mon(c) return M.is(c) and c:IsType(TYPE_MONSTER) end
	function M.spell(c) return M.is(c) and c:IsType(TYPE_SPELL) end
	function M.normal(c) return M.is(c) and c:GetOriginalType()==TYPE_SPELL end
	function M.face(c) return c:IsFaceup() and M.is(c) end
	function M.main(_,tp) return Duel.GetTurnPlayer()==tp and Duel.IsMainPhase() end
	function M.banish(e,tp,eg,ep,ev,re,r,rp,chk)
		local c=e:GetHandler()
		if chk==0 then return c:IsAbleToRemoveAsCost() end
		Duel.Remove(c,POS_FACEUP,REASON_COST)
	end
	function M.has(p,code)
		return Duel.IsExistingMatchingCard(function(c) return c:IsFaceup() and c:IsCode(code) end,p,LOCATION_SZONE,0,1,nil)
	end
	function M.search(tp,loc,f,optional)
		local function valid(c) return f(c) and c:IsAbleToHand() end
		if not Duel.IsExistingMatchingCard(valid,tp,loc,0,1,nil) then return end
		if optional and not Duel.SelectYesNo(tp,210) then return end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(valid),tp,loc,0,1,1,nil)
		if Duel.SendtoHand(g,nil,REASON_EFFECT)>0 then
			Duel.ConfirmCards(1-tp,g)
			return true
		end
	end
	function M.stat(c,loc,own,filter,value)
		for _,code in ipairs({EFFECT_UPDATE_ATTACK,EFFECT_UPDATE_DEFENSE}) do
			local e=Effect.CreateEffect(c)
			e:SetType(EFFECT_TYPE_FIELD)
			e:SetCode(code)
			e:SetRange(loc)
			e:SetTargetRange(own and LOCATION_MZONE or 0,own and 0 or LOCATION_MZONE)
			if filter then e:SetTarget(function(_,tc) return filter(tc) end) end
			e:SetValue(value)
			c:RegisterEffect(e)
		end
	end
	function M.effect(c,t,code,range,limit,op)
		local e=Effect.CreateEffect(c)
		e:SetType(t)
		if code then e:SetCode(code) end
		if range then e:SetRange(range) end
		if limit then e:SetCountLimit(1,limit) end
		e:SetOperation(op)
		return e
	end
	function M.summon(c,e)
		e:SetProperty(EFFECT_FLAG_DELAY)
		e:SetCode(EVENT_SUMMON_SUCCESS)
		c:RegisterEffect(e)
		local esp=e:Clone()
		esp:SetCode(EVENT_SPSUMMON_SUCCESS)
		c:RegisterEffect(esp)
	end
	function M.spfilter(c,e,tp)
		if c:IsLocation(LOCATION_EXTRA) then
			if c:IsFacedown() or Era.GetLocationCountFromExFree(tp,tp,nil,c)<=0 then return false end
		elseif Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return false end
		return c:IsCanBeSpecialSummoned(e,0,tp,false,false)
	end
	function M.summonOne(e,tp,loc,f,disable)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(f),tp,loc,0,1,1,nil,e,tp)
		local tc=g:GetFirst()
		if not tc or not Era.SpecialSummonStepFromExFree(tc,0,tp,tp,false,false,POS_FACEUP) then return false end
		if disable then
			for _,code in ipairs({EFFECT_DISABLE,EFFECT_DISABLE_EFFECT}) do
				local d=Effect.CreateEffect(e:GetHandler())
				d:SetType(EFFECT_TYPE_SINGLE)
				d:SetCode(code)
				d:SetReset(RESET_EVENT+RESETS_STANDARD)
				tc:RegisterEffect(d)
			end
		end
		Duel.SpecialSummonComplete()
		return true
	end
	function M.redraw(p)
		local g=Duel.GetFieldGroup(p,LOCATION_HAND,0)
		local n=Duel.SendtoDeck(g,p,SEQ_DECKSHUFFLE,REASON_EFFECT)
		if n>0 then Duel.Draw(p,n,REASON_EFFECT) end
	end
	function M.recoverScale(c,id)
		local function valid(tc,e,tp)
			return M.face(tc) and tc:GetOriginalType()&TYPE_MONSTER~=0 and M.spfilter(tc,e,tp)
		end
		local e=M.effect(c,EFFECT_TYPE_IGNITION,nil,LOCATION_GRAVE,id,function(e,tp)
			local tc=Duel.GetFirstTarget()
			if tc and tc:IsRelateToEffect(e) and valid(tc,e,tp) then Era.SpecialSummonFromExFree(tc,0,tp,tp,false,false,POS_FACEUP) end
		end)
		e:SetCategory(CATEGORY_SPECIAL_SUMMON)
		e:SetProperty(EFFECT_FLAG_CARD_TARGET)
		e:SetCost(M.banish)
		e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
			if chkc then return chkc:IsControler(tp) and chkc:IsLocation(LOCATION_SZONE) and valid(chkc,e,tp) end
			if chk==0 then return Duel.IsExistingTarget(valid,tp,LOCATION_SZONE,0,1,nil,e,tp) end
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
			local g=Duel.SelectTarget(tp,valid,tp,LOCATION_SZONE,0,1,1,nil,e,tp)
			Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,g,1,0,0)
		end)
		c:RegisterEffect(e)
	end
	function M.drug(p) return Duel.GetFlagEffectLabel(p,79859) or 0 end
	function M.overflow(tp)
		local n=Duel.GetFieldGroupCount(tp,0,LOCATION_DECK)-40
		if n>0 then Duel.Draw(1-tp,n,REASON_EFFECT) end
	end
	function M.erase(tc) return M.spell(tc) and not tc:IsHasEffect(EFFECT_CANNOT_USE_AS_COST) end
	function M.rewrite(c,id,kind,range)
		local cube=id==99737
		local isSZone=range==LOCATION_PZONE or range==LOCATION_SZONE
		local function replace(_,p)
			M.create(p,LOCATION_HAND,1,cube and M.cube or M.standard)
		end
		local e=M.effect(c,isSZone and EFFECT_TYPE_FIELD+EFFECT_TYPE_QUICK_O or EFFECT_TYPE_QUICK_O,
			EVENT_CHAINING,range,not cube and id+300000 or nil,function(e,tp,eg,ep,ev)
				if Duel.GetChainInfo(ev,CHAININFO_TRIGGERING_EFFECT) then Duel.ChangeChainOperation(ev,replace) end
			end)
		e:SetCondition(function(e,tp,eg,ep,ev,re,r,rp)
			return (not isSZone or e:GetHandler():IsFaceup()) and rp~=tp and (not kind or re:IsActiveType(kind)) and not M.is(re:GetHandler()) and Duel.IsChainDisablable(ev)
		end)
		if cube then
			e:SetCost(function(e,tp,eg,ep,ev,re,r,rp,chk)
				if chk==0 then return Duel.IsExistingMatchingCard(M.erase,tp,0,LOCATION_GRAVE,2,nil) end
				Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
				local g=Duel.SelectMatchingCard(tp,M.erase,tp,0,LOCATION_GRAVE,2,2,nil)
				Duel.Vanish(g,REASON_COST)
			end)
		elseif isSZone then
			e:SetCost(function(e,tp,eg,ep,ev,re,r,rp,chk)
				if chk==0 then return Duel.CheckReleaseGroup(tp,M.face,1,nil) end
				Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RELEASE)
				Duel.Release(Duel.SelectReleaseGroup(tp,M.face,1,1,nil),REASON_COST)
			end)
		end
		c:RegisterEffect(e)
	end
	function M.pendulum(c,id,kind)
		Era.EnablePendulumAttribute(c,id~=99737)
		local lock=Effect.CreateEffect(c)
		lock:SetType(EFFECT_TYPE_FIELD)
		lock:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
		lock:SetRange(LOCATION_SZONE)
		lock:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
		lock:SetTargetRange(1,0)
		lock:SetCondition(function(e) return e:GetHandler():IsFaceup() end)
		lock:SetTarget(function(e,tc,p,st)
			return st&SUMMON_TYPE_PENDULUM==SUMMON_TYPE_PENDULUM and not (tc:IsLevel(3) and M.is(tc))
		end)
		c:RegisterEffect(lock)
		M.rewrite(c,id,kind,LOCATION_SZONE)
		local function room(p) return Era.CanPlacePendulumInSZone(p) end
		local back=M.effect(c,EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O,EVENT_TO_DECK,LOCATION_EXTRA,id+200000,function(e,tp)
			if c:IsRelateToEffect(e) and room(tp) then Era.PlacePendulumInSZone(c,tp,tp,c) end
		end)
		back:SetProperty(EFFECT_FLAG_DELAY)
		back:SetCondition(function(e,tp)
			return c:IsFaceup() and c:IsLocation(LOCATION_EXTRA) and c:IsPreviousLocation(LOCATION_MZONE) and room(tp)
		end)
		c:RegisterEffect(back)
		if not kind then return end
		local function valid(tc) return M.is(tc) and tc:IsType(kind) and tc:IsAbleToHand() end
		local search=M.effect(c,EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O,nil,nil,id,function(e,tp)
			M.search(tp,LOCATION_DECK,valid)
		end)
		search:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
		search:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
			if chk==0 then return Duel.IsExistingMatchingCard(valid,tp,LOCATION_DECK,0,1,nil) end
			Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
		end)
		M.summon(c,search)
	end
end

function Era.GenerateMC(tp,source)
	return Era.MC.create(1-tp,LOCATION_HAND,1,Era.MC.standard):GetFirst()
end

function Era.InitMCSpell(c,id)
	local e=Era.MC.effect(c,EFFECT_TYPE_ACTIVATE,EVENT_FREE_CHAIN,nil,nil,function(e,tp)
		local n=Duel.GetMatchingGroupCount(Card.IsCode,tp,LOCATION_GRAVE,0,c,id)
		-- Snapshot the Channel before the chain continues. Low 16 bits hold the copy count.
		if Era.MC.has(1-tp,79695) then n=n+0x10000 end
		Era.Trigger(e:GetHandler(),"control",nil,n)
	end)
	c:RegisterEffect(e)
	-- All thirteen ERBs key the hand penalty to 79840, once in total.
	local penalty=Era.MC.effect(c,EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS,EVENT_PHASE+PHASE_END,LOCATION_HAND,79840,function(e,tp)
		local n=Duel.GetMatchingGroupCount(Era.MC.is,tp,LOCATION_HAND,0,nil)
		if n>0 then Duel.Damage(tp,n*100,REASON_EFFECT) end
	end)
	penalty:SetCondition(function(e,tp) return Duel.GetTurnPlayer()==tp end)
	c:RegisterEffect(penalty)
end

---Duel event for the existing EraDuel events (Data/Events/.../EraDuel_*_Events.json, trigger OnDuelEffect, keyed by
---duelCardId + duelTrigger). Unity resolves the characters from (owner, code) and runs the event on committed moves.
---Notify id "duel:<cardId>:<trigger>", params: owner seat, source code (doer or c), counters, target count, (owner, code) pairs.
function Era.Trigger(c,trigger,targets,counters,doer,tp,frame)
	tp=tp or c:GetControler()
	local src=doer or c
	local list={}
	if targets then
		if aux.GetValueType(targets)=="Card" then list={targets}
		else for tc in aux.Next(targets) do list[#list+1]=tc end end
	end
	local params={Era.OriginCode(src),counters or 0,#list}
	for i=1,math.min(#list,12) do
		params[#params+1]=Era.OriginOwner(list[i])
		params[#params+1]=Era.OriginCode(list[i])
	end
	-- Optional framing bits after the unchanged target pairs. 1 skips the opening, 2 the closing.
	if frame and frame~=0 then params[#params+1]=frame end
	Era.NotifyCards(tp,src,list)
	Stage.Notify("duel:"..c:GetOriginalCode()..":"..trigger,tp,table.unpack(params))
end

---Like Era.Trigger, but emits under an explicit cardId (e.g. eraocgId for non-ERA official OCG cards).
function Era.TriggerAs(cardId,c,trigger,targets,counters,doer,tp,frame)
	tp=tp or c:GetControler()
	local src=doer or c
	local list={}
	if targets then
		if aux.GetValueType(targets)=="Card" then list={targets}
		else for tc in aux.Next(targets) do list[#list+1]=tc end end
	end
	local params={Era.OriginCode(src),counters or 0,#list}
	for i=1,math.min(#list,12) do
		params[#params+1]=Era.OriginOwner(list[i])
		params[#params+1]=Era.OriginCode(list[i])
	end
	if frame and frame~=0 then params[#params+1]=frame end
	Era.NotifyCards(tp,src,list)
	Stage.Notify("duel:"..cardId..":"..trigger,tp,table.unpack(params))
end

-- Non-ERA OCG cards with End Phase equip reactions (オプション_ERA外調教: Cyberdark & Vylon).
-- Called from initial_effect(c) in OcgScriptsEra/c<ocgId>.lua so Duel.RegisterEffect never runs at create_duel load time.
function Era.RegisterNonEraEquipReaction(c,eraId)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e:SetCode(EVENT_PHASE+PHASE_END)
	e:SetRange(LOCATION_MZONE)
	e:SetCountLimit(1)
	e:SetCondition(function(ev) return ev:GetHandler():IsFaceup() end)
	e:SetOperation(function(ev,tp)
		local h=ev:GetHandler()
		local eqs=h:GetEquipGroup()
		for eq in aux.Next(eqs) do
			if eq:IsFaceup() and Era.IsFemale(eq) then
				Era.TriggerAs(eraId,h,"equip",eq,0,h,tp)
			end
		end
	end)
	c:RegisterEffect(e)
end

-- JP 79892 L200/291, 39913 L266, 99666 L243 and 39912 L477. Select one
-- represented female opponent deck copy, independently of the ally, group or host.
-- Only notify: no extra deck movement, reveal prompt or changes to effect eligibility.
local function productionCandidate(tc)
	return Era.IsFemale(tc) and Era.HasCharacter(Era.OriginCode(tc))
end
function Era.MachineProduction(c,tp,trigger,doer)
	local pool=Duel.GetMatchingGroup(productionCandidate,tp,0,LOCATION_DECK,nil)
	if #pool==0 then return end
	local index=#pool==1 and 0 or Duel.GetRandomNumber(0,#pool-1)
	local tc=pool:GetFirst()
	for i=1,index do tc=pool:GetNext() end
	Era.Trigger(c,trigger,tc,0,doer or c,tp)
end

-- Event-only links. Do not change a fusion's name, materials or legal targets.
-- A new field instance must never inherit a previous intake by accident.
local machineHosts={}
function Era.MachineHost(c)
	if c:GetOriginalCode()==39910 then return c:GetEquipTarget() end
	if c:GetFlagEffect(ERA_FLAG_ORIGIN_CODE)>0 then return c end
	local held=machineHosts[c]
	if held and held.field==c:GetFieldID() and Era.OriginCode(held.card)==held.code then return held.card end
end
function Era.MachineIntake(c,tc)
	if not tc or not c:IsFaceup() or not c:IsLocation(LOCATION_MZONE) then return end
	tc=Era.MachineHost(tc) or tc
	local held=machineHosts[c]
	if held and held.field==c:GetFieldID() and held.card==tc then return end
	machineHosts[c]={field=c:GetFieldID(),card=tc,code=Era.OriginCode(tc)}
	local id=c:GetOriginalCode()
	if id==39907 or id==39908 or id==39909 or id==39911 then
		Era.Trigger(c,"conversion",tc,0,c)
	end
end
function Era.MachineFusionIntake(sc)
	local id=sc:GetOriginalCode()
	if id~=39907 and id~=39908 and id~=39909 and id~=39911 and id~=39913 then return end
	if not sc:IsSummonType(SUMMON_TYPE_FUSION) then return end
	local mat=sc:GetMaterial()
	if not mat then return end
	for tc in aux.Next(mat) do
		if tc:GetFlagEffect(ERA_FLAG_ORIGIN_CODE)>0 then
			Era.MachineIntake(sc,tc)
			return
		end
	end
end
function Era.MachineEnd(c)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e:SetCode(EVENT_PHASE+PHASE_END)
	e:SetRange(c:GetOriginalCode()==39910 and LOCATION_SZONE or LOCATION_MZONE)
	e:SetCountLimit(1)
	e:SetOperation(function(e)
		local machine=e:GetHandler()
		local host=Era.MachineHost(machine)
		if host then Era.Trigger(machine,"host_end",host,0,machine) end
	end)
	c:RegisterEffect(e)
end
function Era.MachineDefeated(c)
	local e=Effect.CreateEffect(c)
	local sandbag=c:GetOriginalCode()==39905
	e:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e:SetCode(sandbag and EVENT_BATTLE_DESTROYED or EVENT_BATTLE_DESTROYING)
	e:SetOperation(function(e)
		local machine=e:GetHandler()
		local tc=sandbag and machine:GetReasonCard() or machine:GetBattleTarget()
		if not tc or not Era.IsFemale(tc) then return end
		if sandbag and (not machine:IsLocation(LOCATION_GRAVE) or not tc:IsLocation(LOCATION_MZONE)) then return end
		Era.Trigger(machine,"defeated",tc,0,machine)
	end)
	c:RegisterEffect(e)
end

---eraOCG2 TOKEN_TRANSFORM: monster tc (on the field) becomes its race's slave token in the same zone, controlled
---and owned by player tp, remembering the original card (its character). Returns the token or nil.
function Era.SlaveTokenCode(tc)
	local race=tc:GetRace()
	for _,m in ipairs(ERA_RACE_NUMBER) do
		if race&m[1]~=0 then return ERA_SLAVE_TOKEN_BASE+m[2] end
	end
	return ERA_SLAVE_TOKEN_BASE+17
end
function Era.TransformToSlave(tp,tc,reason_effect)
	if not tc:IsLocation(LOCATION_MZONE) then return nil end
	local code,owner,gender=Era.CopyIdentity(tc)
	local zone=1<<tc:GetSequence()
	if tc:GetControler()~=tp then zone=0x1f end
	local token=Duel.CreateToken(tp,Era.SlaveTokenCode(tc))
	if Duel.Remove(tc,POS_FACEDOWN,REASON_RULE)==0 then return nil end
	if Duel.SpecialSummonStep(token,0,tp,tp,true,false,POS_FACEUP_DEFENSE,zone) then
		Duel.SpecialSummonComplete()
		Era.SetStoredCharacter(token,token,code,owner,gender)
		return token
	end
	Duel.SpecialSummonComplete()
	return nil
end

---Attaches `count` (default 1) pure Xyz Material Tokens to `xyz` (exist only in overlay; vanish when detached).
function Era.AddXyzMaterial(xyz,tp,count)
	if not xyz or not xyz:IsFaceup() or not xyz:IsType(TYPE_XYZ) or not xyz:IsLocation(LOCATION_MZONE) then return 0 end
	local n=count or 1
	if n<=0 then return 0 end
	local g=Group.CreateGroup()
	for i=1,n do
		g:AddCard(Duel.CreateToken(tp,ERA_XYZ_MATERIAL_TOKEN))
	end
	Duel.Overlay(xyz,g)
	return n
end

---True when card c triggered a specific material summon event (eraOCG2 MZ_言発).
function Era.HasMatEvent(c)
	return c and c:GetFlagEffect(ERA_FLAG_MAT_EVENT)>0
end
function Era.SetMatEvent(c)
	if not c then return end
	c:RegisterFlagEffect(ERA_FLAG_MAT_EVENT,RESET_EVENT+RESETS_STANDARD,0,1)
end

---True when card c is an E.R.A card (via EraCardTable generated by OcgDuelHost, or ERA-only setcodes).
function Era.IsEraCard(c)
	if not c then return false end
	if ERA_FLAG_ERA_CARD and c:GetFlagEffect(ERA_FLAG_ERA_CARD)>0 then return true end
	if EraCardTable and (EraCardTable[c:GetOriginalCode()] or EraCardTable[Era.OriginCode(c)]) then
		return true
	end
	--Note: SET_VIRTUOUS_MAIDEN is shared with pure OCG Dogmatika maidens (e.g. 60303688 Ecclesia) and is not E.R.A-only.
	return c:IsSetCard(SET_SLAVE) or c:IsSetCard(SET_DOGMARRA)
		or c:IsSetCard(SET_BYSTIAL_HOST)
		or c:IsSetCard(SET_CRYSISTER) or c:IsSetCard(SET_CATHARSISTER) or c:IsSetCard(SET_EVIL_SPIRIT)
		or c:IsSetCard(SET_MAD_MACHINE) or c:IsSetCard(SET_MC) or c:IsSetCard(SET_A_SKY_STRIKER) or c:IsSetCard(SET_DOT_ZIN)
		or c:IsSetCard(SET_INDECENTURION) or c:IsSetCard(SET_SHADDOLL_ERA) or c:IsSetCard(SET_SEX_PATRON)
		or c:IsSetCard(SET_PINZHEN) or c:IsSetCard(SET_ROGUE)
		or c:IsSetCard(SET_HOLSTEIN) or c:IsSetCard(SET_KAIKANJU) or c:IsSetCard(SET_KAIKAN_MAIDEN)
		or c:IsSetCard(SET_SLAVELSWARM) or c:IsSetCard(SET_CAPTIVELSWARM) or c:IsSetCard(SET_ILLUSION_EYES)
end

--Specific material summon events (eraOCG2 指定素材イベント.ERB) + generic ERA NSFW fallback.
local function matHasCode(c,codes)
	local c1,c2,c3=c:GetCode(),c:GetOriginalCode(),Era.OriginCode(c)
	for i=1,#codes do
		local id=codes[i]
		if c1==id or c2==id or c3==id then return true end
	end
	return false
end

local function matFind(mg,codes)
	for mc in aux.Next(mg) do
		if matHasCode(mc,codes) then return mc end
	end
	return nil
end

local function matSummonKind(sc)
	local st=sc:GetSummonType()
	if st&SUMMON_TYPE_FUSION==SUMMON_TYPE_FUSION then return 1 end
	if st&SUMMON_TYPE_SYNCHRO==SUMMON_TYPE_SYNCHRO then return 2 end
	if st&SUMMON_TYPE_XYZ==SUMMON_TYPE_XYZ then return 3 end
	if st&SUMMON_TYPE_LINK==SUMMON_TYPE_LINK then return 4 end
	if st&SUMMON_TYPE_RITUAL==SUMMON_TYPE_RITUAL then return 5 end
	return 0
end

local function matEmit(tp,trigger,doer,targets,summonKind)
	local list=targets or {}
	local src=doer or list[1]
	local srcCode=src and Era.OriginCode(src) or 0
	local params={srcCode,summonKind or 0,#list}
	for i=1,math.min(#list,12) do
		params[#params+1]=Era.OriginOwner(list[i])
		params[#params+1]=Era.OriginCode(list[i])
	end
	Era.NotifyCards(tp,src,list)
	Stage.Notify("duel:0:"..trigger,tp,table.unpack(params))
end

local function matBaseId(c)
	if not c then return nil end
	local tbl=EraCharacterBaseTable
	if not tbl then return nil end
	return tbl[Era.OriginCode(c)] or tbl[c:GetOriginalCode()] or tbl[c:GetCode()]
end

--Match a material card by its attached character baseID (resolved via OriginCode first so stored/renamed hosts still match).
--Falls back to card code lists when EraCharacterBaseTable has no entry (e.g. standalone Lua tests without catalog baseIDs).
--corrupted: nil = any form, true = E.R.A card only, false = non-E.R.A card only.
local function matHasChar(c,baseId,fallbackCodes,corrupted)
	if not c then return false end
	if corrupted==true and not Era.IsEraCard(c) then return false end
	if corrupted==false and Era.IsEraCard(c) then return false end
	local tbl=EraCharacterBaseTable
	local c2=Era.OriginCode2(c)
	if tbl then
		local bid=matBaseId(c)
		if bid==baseId then return true end
		if c2>0 and tbl[c2]==baseId then return true end
		if bid then return false end
	end
	if fallbackCodes then
		if matHasCode(c,fallbackCodes) then return true end
		if c2>0 then
			for _,id in ipairs(fallbackCodes) do
				if c2==id then return true end
			end
		end
	end
	return false
end

local function matFindChar(mg,baseId,fallbackCodes,corrupted)
	for mc in aux.Next(mg) do
		if matHasChar(mc,baseId,fallbackCodes,corrupted) then return mc end
	end
	return nil
end

local function matEmitCodes(tp,trigger,doer,targetCodes,summonKind)
	local srcCode=doer and Era.OriginCode(doer) or (targetCodes[1] or 0)
	local owner=doer and Era.OriginOwner(doer) or tp
	local params={srcCode,summonKind or 0,#targetCodes}
	for i=1,math.min(#targetCodes,12) do
		params[#params+1]=owner
		params[#params+1]=targetCodes[i]
	end
	Era.NotifyCards(tp,doer,{})
	Stage.Notify("duel:0:"..trigger,tp,table.unpack(params))
end

local MAT_ALBAZ={68468459}
local MAT_ALUBER={62962630,45005708}
local MAT_ECCLESIA_ANY={60303688,55273560,39630}
local MAT_ANY_ELIS={16474916,39780}
local MAT_ANY_STELLA={43863925,39781}
local MAT_ANY_SOPHIA={5352328,39782}
local MAT_ANY_IRENE={79858629,39783}
local MAT_ANY_MARTHA={37343995,59780}

local function checkMaterialEventForCard(sc)
	if not sc or not sc:IsFaceup() then return end
	local mg=sc:GetMaterial()
	if (not mg or #mg==0) and sc:IsType(TYPE_XYZ) then mg=sc:GetOverlayGroup() end
	if not mg or #mg==0 then return end
	local tp=sc:GetSummonPlayer()
	local kind=matSummonKind(sc)
	local matched=false

	--1. Single-material Exosister / Crysister Xyz transformations (distinguished by E.R.A tag)
	if matHasCode(sc,{42741437}) then
		local exo=matFindChar(mg,"era_duel_2100",MAT_ANY_ELIS,false)
		if exo then matEmit(tp,"mat_exo_elis",exo,{sc},kind); matched=true
		else
			local cry=matFindChar(mg,"era_duel_2100",MAT_ANY_ELIS,true)
			if cry then matEmit(tp,"mat_cry_elis",cry,{sc},kind); matched=true end
		end
	elseif matHasCode(sc,{78135071}) then
		local exo=matFindChar(mg,"era_duel_2101",MAT_ANY_STELLA,false)
		if exo then matEmit(tp,"mat_exo_stella",exo,{sc},kind); matched=true
		else
			local cry=matFindChar(mg,"era_duel_2101",MAT_ANY_STELLA,true)
			if cry then matEmit(tp,"mat_cry_stella",cry,{sc},kind); matched=true end
		end
	elseif matHasCode(sc,{41524885}) then
		local exo=matFindChar(mg,"era_duel_2102",MAT_ANY_SOPHIA,false)
		if exo then matEmit(tp,"mat_exo_sophia",exo,{sc},kind); matched=true
		else
			local cry=matFindChar(mg,"era_duel_2102",MAT_ANY_SOPHIA,true)
			if cry then matEmit(tp,"mat_cry_sophia",cry,{sc},kind); matched=true end
		end
	elseif matHasCode(sc,{5530780}) then
		local exo=matFindChar(mg,"era_duel_2103",MAT_ANY_IRENE,false)
		if exo then matEmit(tp,"mat_exo_irene",exo,{sc},kind); matched=true
		else
			local cry=matFindChar(mg,"era_duel_2103",MAT_ANY_IRENE,true)
			if cry then matEmit(tp,"mat_cry_irene",cry,{sc},kind); matched=true end
		end
	elseif matHasCode(sc,{42104}) then
		local exo=matFindChar(mg,"era_duel_2104",MAT_ANY_MARTHA,false)
		if exo then matEmit(tp,"mat_exo_martha",exo,{sc},kind); matched=true end
	end

	--2. Fiendsmith Crysister (59784) + Fiendsmith Engraver (60764609)
	if matHasCode(sc,{59784}) then
		local fs=matFind(mg,{60764609})
		if fs then matEmit(tp,"mat_fiendsmith_crysister",fs,{sc},kind); matched=true end
	end

	--3. Catharsister Marfas (59783) + Crysister Martha (era_duel_2104, E.R.A) + Elistella (59781) + Sophirene (59782)
	--指定素材イベント.ERB L295–304: Martha (2104) caresses all four constituent sisters (2100..2103) in source order.
	if matHasCode(sc,{59783}) then
		local martha=matFindChar(mg,"era_duel_2104",MAT_ANY_MARTHA,true)
		local elis=matFind(mg,{59781})
		local soph=matFind(mg,{59782})
		if martha and elis and soph then
			Era.SetMatEvent(sc)
			matEmitCodes(tp,"mat_catharsister_marfas",martha,{39780,39781,39782,39783},kind)
			matched=true
		end
	end

	--4. Catharsister Elistella (59781) + Elis (era_duel_2100) + Stella (era_duel_2101)
	if matHasCode(sc,{59781}) then
		local elis=matFindChar(mg,"era_duel_2100",MAT_ANY_ELIS,nil)
		local stella=matFindChar(mg,"era_duel_2101",MAT_ANY_STELLA,nil)
		if elis and stella then
			Era.SetMatEvent(sc)
			matEmit(tp,"mat_catharsister_elistella",elis,{stella},kind)
			matched=true
		end
	end

	--5. Catharsister Sophirene (59782) + Sophia (era_duel_2102) + Irene (era_duel_2103)
	if matHasCode(sc,{59782}) then
		local sophia=matFindChar(mg,"era_duel_2102",MAT_ANY_SOPHIA,nil)
		local irene=matFindChar(mg,"era_duel_2103",MAT_ANY_IRENE,nil)
		if sophia and irene then
			Era.SetMatEvent(sc)
			matEmit(tp,"mat_catharsister_sophirene",sophia,{irene},kind)
			matched=true
		end
	end

	--6. Vaalmonica Lascivia (59643) + Succube Vaalmonica (39643) + Selettrice Vaalmonica (23093373)
	if matHasCode(sc,{59643}) then
		local succ=matFind(mg,{39643})
		local sele=matFind(mg,{23093373,2140})
		if succ and sele then
			Era.SetMatEvent(sc)
			matEmit(tp,"mat_vaalmonica_lascivia",succ,{sele},kind)
			matched=true
		end
	end

	--7. Albaz (era_duel_1884) + Ecclesia (era_duel_1880) — matches stored/renamed hosts carrying Ecclesia.
	local albaz=matFindChar(mg,"era_duel_1884",MAT_ALBAZ,nil)
	if albaz then
		local ecc=matFindChar(mg,"era_duel_1880",MAT_ECCLESIA_ANY,nil)
		if ecc and ecc~=albaz then
			matEmit(tp,"mat_albaz_ecclesia",albaz,{ecc},kind)
			matched=true
		end
	end

	--8. Aluber (era_duel_1885) + Ecclesia (era_duel_1880): E.R.A form fires NSFW slave scene, pure form fires SFW scene.
	local aluber=matFindChar(mg,"era_duel_1885",MAT_ALUBER,nil)
	if aluber then
		local slaveEcc=matFindChar(mg,"era_duel_1880",MAT_ECCLESIA_ANY,true)
		if slaveEcc and slaveEcc~=aluber then
			matEmit(tp,"mat_aluber_ecclesia_slave",aluber,{slaveEcc},kind)
			matched=true
		else
			local pureEcc=matFindChar(mg,"era_duel_1880",MAT_ECCLESIA_ANY,false)
			if pureEcc and pureEcc~=aluber then
				matEmit(tp,"mat_aluber_ecclesia",aluber,{pureEcc},kind)
				matched=true
			end
		end
	end

	if matched then return end

	--9. Generic ERA NSFW material fallback:
	--Fires when the summoned monster OR any material is an E.R.A card, and there is a distinct gendered pair.
	local hasEra=Era.IsEraCard(sc)
	if not hasEra then
		for mc in aux.Next(mg) do
			if Era.IsEraCard(mc) then hasEra=true; break end
		end
	end
	if not hasEra then return end

	local participants={}
	local seenCodes={}
	local function addPart(c)
		if not c then return end
		local g=Era.Gender(c)
		if g==ERA_GENDER_NONE then return end
		local code=Era.OriginCode(c)
		if seenCodes[code] then return end
		seenCodes[code]=true
		participants[#participants+1]=c
	end
	for mc in aux.Next(mg) do addPart(mc) end
	if #participants<2 then addPart(sc) end
	if #participants<2 then return end

	--Prefer HasPenis (doer) + distinct Female (receiver)
	for i=1,#participants do
		if Era.HasPenis(participants[i]) then
			for j=1,#participants do
				if i~=j and Era.IsFemale(participants[j]) then
					matEmit(tp,"mat_generic_mf",participants[i],{participants[j]},kind)
					return
				end
			end
		end
	end
	--Next: two distinct Females (Yuri)
	local f1=nil
	for i=1,#participants do
		if Era.IsFemale(participants[i]) then
			if not f1 then f1=participants[i]
			else
				matEmit(tp,"mat_generic_ff",f1,{participants[i]},kind)
				return
			end
		end
	end
	--Next: two distinct Males
	local m1=nil
	for i=1,#participants do
		if Era.IsMale(participants[i]) then
			if not m1 then m1=participants[i]
			else
				matEmit(tp,"mat_generic_mm",m1,{participants[i]},kind)
				return
			end
		end
	end
end

--Sky Striker Ace Link-1 (Kagari, Shizuku, Hayate, Kaina, Amatsu), Link-2 Zeke,
--Diabell's Goblin Bikers (59655, default Diabellstar 72270339), and Exosisters Magnifica (59242457, up to 2 female materials).
local SKY_STRIKER_L1={[63288573]=true,[90673288]=true,[8491308]=true,[12421694]=true,[25072579]=true}
local SKY_STRIKER_ZEKE=75147529
local SKY_STRIKER_RAYE=26077387
local SKY_STRIKER_ROZE=37351133
local DIABELL_RIDERS=59655
local DIABELLSTAR_DEFAULT=72270339
local EXOSISTER_MAGNIFICA=59242457

local function applyPilotInheritance(sc)
	if not sc or not sc:IsFaceup() then return end
	local orig=sc:GetOriginalCode()
	--Exosisters Magnifica (59242457): hold up to 2 distinct female character materials without altering its card name.
	if orig==EXOSISTER_MAGNIFICA then
		if not sc:IsSummonType(SUMMON_TYPE_XYZ) then return end
		sc:ResetFlagEffect(ERA_FLAG_ORIGIN_CODE)
		sc:ResetFlagEffect(ERA_FLAG_ORIGIN_OWNER)
		sc:ResetFlagEffect(ERA_FLAG_ORIGIN_CODE_2)
		sc:ResetFlagEffect(ERA_FLAG_ORIGIN_OWNER_2)
		local mg=sc:GetMaterial()
		if not mg or #mg==0 then mg=sc:GetOverlayGroup() end
		if not mg or #mg==0 then return end
		local held,seen={},{}
		local tbl=EraCharacterBaseTable
		for mc in aux.Next(mg) do
			if Era.IsFemale(mc) then
				local owner=Era.OriginOwner(mc)
				for _,code in ipairs(Era.OriginCodes(mc)) do
					if Era.HasCharacter(code) then
						local key=(tbl and tbl[code]) or code
						if not seen[key] then
							seen[key]=true
							held[#held+1]={code,owner}
							if #held==2 then break end
						end
					end
				end
				if #held==2 then break end
			end
		end
		if #held>=1 then
			Era.SetOrigin(sc,held[1][1],held[1][2],0)
			if #held>=2 then
				Era.SetSecondaryOrigin(sc,held[2][1],held[2][2],0)
			end
		end
		return
	end
	--Diabell's Goblin Bikers (59655): standard Xyz Summon binds to its female character material (preferring Diabell), defaulting to Diabellstar.
	--Alt Xyz Summon (c59655.spop) has empty GetMaterial() here and applies Era.SetStoredCharacter immediately afterward.
	if orig==DIABELL_RIDERS then
		if not sc:IsSummonType(SUMMON_TYPE_XYZ) then return end
		sc:ResetFlagEffect(ERA_FLAG_ORIGIN_CODE)
		sc:ResetFlagEffect(ERA_FLAG_ORIGIN_OWNER)
		sc:ResetFlagEffect(ERA_FLAG_ORIGIN_CODE_2)
		sc:ResetFlagEffect(ERA_FLAG_ORIGIN_OWNER_2)
		sc:ResetEffect(EFFECT_CHANGE_CODE,RESET_CODE)
		local mg=sc:GetMaterial()
		if not mg or #mg==0 then mg=sc:GetOverlayGroup() end
		if not mg or #mg==0 then return end
		local pOwner,pCode=nil,nil
		for mc in aux.Next(mg) do
			if Era.IsFemale(mc) then
				local code=Era.OriginCode(mc)
				if Era.HasCharacter(code) then
					if mc:IsSetCard(SET_DIABELL) then
						pOwner,pCode=Era.OriginOwner(mc),code
						break
					elseif not pCode then
						pOwner,pCode=Era.OriginOwner(mc),code
					end
				end
			end
		end
		if not pCode then return end
		Era.SetOrigin(sc,pCode,pOwner,0)
		if pCode~=DIABELLSTAR_DEFAULT then
			local eCode=Effect.CreateEffect(sc)
			eCode:SetType(EFFECT_TYPE_SINGLE)
			eCode:SetProperty(EFFECT_FLAG_SINGLE_RANGE+EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
			eCode:SetCode(EFFECT_CHANGE_CODE)
			eCode:SetRange(LOCATION_MZONE)
			eCode:SetValue(pCode)
			eCode:SetReset(RESET_EVENT+RESETS_STANDARD)
			sc:RegisterEffect(eCode,true)
		end
		return
	end
	if not sc:IsSummonType(SUMMON_TYPE_LINK) then return end
	local isL1=SKY_STRIKER_L1[orig]==true
	local isZeke=(orig==SKY_STRIKER_ZEKE)
	if not isL1 and not isZeke then return end
	--Clear any stale pilot flags from a previous summon of this card
	sc:ResetFlagEffect(ERA_FLAG_ORIGIN_CODE)
	sc:ResetFlagEffect(ERA_FLAG_ORIGIN_OWNER)
	sc:ResetFlagEffect(ERA_FLAG_ORIGIN_CODE_2)
	sc:ResetFlagEffect(ERA_FLAG_ORIGIN_OWNER_2)
	local mg=sc:GetMaterial()
	if not mg or #mg==0 then return end
	local pOwner,pCode=nil,nil
	for mc in aux.Next(mg) do
		if Era.IsFemale(mc) then
			local code=Era.OriginCode(mc)
			if Era.HasCharacter(code) then
				pOwner,pCode=Era.OriginOwner(mc),code
				break
			end
		end
	end
	if not pCode then return end
	local rField=RESET_EVENT+RESETS_STANDARD
	--Origin uses reset=0 so it persists to GY for Link-1 -> Link-1 chains; cleared on next summon
	Era.SetOrigin(sc,pCode,pOwner,0)
	--Always keep Sky Striker Ace setcode
	local eSet=Effect.CreateEffect(sc)
	eSet:SetType(EFFECT_TYPE_SINGLE)
	eSet:SetProperty(EFFECT_FLAG_SINGLE_RANGE+EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	eSet:SetCode(EFFECT_ADD_SETCODE)
	eSet:SetRange(LOCATION_MZONE)
	eSet:SetValue(SET_SKY_STRIKER_ACE)
	eSet:SetReset(rField)
	sc:RegisterEffect(eSet,true)
	local defaultCode=isZeke and SKY_STRIKER_ROZE or SKY_STRIKER_RAYE
	if pCode~=defaultCode then
		local eCode=Effect.CreateEffect(sc)
		eCode:SetType(EFFECT_TYPE_SINGLE)
		eCode:SetProperty(EFFECT_FLAG_SINGLE_RANGE+EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
		eCode:SetCode(EFFECT_CHANGE_CODE)
		eCode:SetRange(LOCATION_MZONE)
		eCode:SetValue(pCode)
		eCode:SetReset(rField)
		sc:RegisterEffect(eCode,true)
	end
end

---Installs the duel-wide Special Summon material-event listener and Arousal-clear sync once per duel.
function Era.InstallMaterialEvents()
	if Era._matEventsInstalled then return end
	Era._matEventsInstalled=true
	-- Alien Shocktrooper (97127906 / eraocgId 27100) is a TYPE_NORMAL monster, so ocgcore does not invoke its initial_effect;
	-- attach its eraOCG2 hidden battle-capture and End Phase training hooks here once per duel.
	local ALIEN_EP_TRIGGERS={"ep_assault","ep_ray","ep_birth","ep_drink"}
	local ae1=Effect.GlobalEffect()
	ae1:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	ae1:SetCode(EVENT_BATTLE_DESTROYED)
	ae1:SetOperation(function(ev,tp,eg)
		for bc in aux.Next(eg) do
			local killer=bc:GetReasonCard()
			if killer and killer:IsFaceup() and killer:IsLocation(LOCATION_MZONE) and killer:GetOriginalCode()==97127906 then
				local kp=killer:GetControler()
				if Duel.GetLocationCount(kp,LOCATION_SZONE)>0 and bc:IsLocation(LOCATION_GRAVE+LOCATION_EXTRA) then
					if Duel.MoveToField(bc,kp,kp,LOCATION_SZONE,POS_FACEUP,true) then
						local ce=Effect.CreateEffect(killer)
						ce:SetCode(EFFECT_CHANGE_TYPE)
						ce:SetType(EFFECT_TYPE_SINGLE)
						ce:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
						ce:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
						ce:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
						bc:RegisterEffect(ce)
						Era.TriggerAs(27100,killer,"capture",bc,0,killer,kp)
					end
				elseif bc:IsAbleToRemove() then
					if Duel.Remove(bc,POS_FACEUP,REASON_EFFECT)>0 then
						Era.TriggerAs(27100,killer,"overflow",bc,0,killer,kp)
					end
				end
			end
		end
	end)
	Duel.RegisterEffect(ae1,0)
	local ae2=Effect.GlobalEffect()
	ae2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	ae2:SetCode(EVENT_PHASE+PHASE_END)
	ae2:SetCountLimit(1)
	ae2:SetCondition(function()
		return Duel.IsExistingMatchingCard(function(tc) return tc:IsFaceup() and tc:GetOriginalCode()==97127906 end,0,LOCATION_MZONE,LOCATION_MZONE,1,nil)
	end)
	ae2:SetOperation(function()
		for p=0,1 do
			local alien=Duel.GetFirstMatchingCard(function(tc) return tc:IsFaceup() and tc:GetOriginalCode()==97127906 end,p,LOCATION_MZONE,0,nil)
			if alien then
				local st=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and tc:IsOriginalType(TYPE_MONSTER) end,p,LOCATION_SZONE,0,nil)
				for tc in aux.Next(st) do
					local trig=ALIEN_EP_TRIGGERS[Duel.GetRandomNumber(1,4)]
					Era.TriggerAs(27100,alien,trig,tc,0,alien,p)
				end
			end
		end
	end)
	Duel.RegisterEffect(ae2,0)
	local e=Effect.GlobalEffect()
	e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e:SetCode(EVENT_SPSUMMON_SUCCESS)
	e:SetOperation(function(e,tp,eg,ep,ev,re,r,rp)
		for sc in aux.Next(eg) do
			applyPilotInheritance(sc)
			Era.MachineFusionIntake(sc)
			checkMaterialEventForCard(sc)
		end
	end)
	Duel.RegisterEffect(e,0)
	local e2=Effect.GlobalEffect()
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e2:SetCode(EVENT_ADJUST)
	e2:SetOperation(function()
		Era.SyncArousalClear()
	end)
	Duel.RegisterEffect(e2,0)
end

--=== Live☆Win / Evil★Win shared helpers ===

---Places up to `amount` Chip Counters (capped at 12) on player tp's active, non-negated 79674 Channel 777.
function Era.AddChannel777Chip(tp,amount)
	if not amount or amount<=0 then return end
	local fc=Duel.GetFieldCard(tp,LOCATION_FZONE,0)
	if fc and fc:IsFaceup() and fc:IsCode(79674) and not fc:IsDisabled() then
		local cur=fc:GetCounter(COUNTER_CHIP)
		local add=math.min(amount,12-cur)
		if add>0 then fc:AddCounter(COUNTER_CHIP,add) end
	end
end

---Grants player tp the permanent Double Up★Challenge duel reward (kisikil=true, lilla=true).
function Era.GrantLiveWinPass(tp,kisikil,lilla)
	if kisikil and Duel.GetFlagEffect(tp,ERA_FLAG_LIVEWIN_KISIKIL_PASS)==0 then
		Duel.RegisterFlagEffect(tp,ERA_FLAG_LIVEWIN_KISIKIL_PASS,0,0,1)
	end
	if lilla and Duel.GetFlagEffect(tp,ERA_FLAG_LIVEWIN_LILLA_PASS)==0 then
		Duel.RegisterFlagEffect(tp,ERA_FLAG_LIVEWIN_LILLA_PASS,0,0,1)
	end
end

---Tosses `count` coins for a Live☆Win card effect.
---Adds 1 Chip Counter to 79674, then applies 59667 (OPT reroll 1 Tails), 59669 (OPT 1 Tails -> Heads),
---and 99674 Ki-sikil pass (OPT shared with Lil-la pass: 1 Tails -> Heads). Returns headsCount.
function Era.LiveWinCoin(tp,count,src)
	local heads=0
	for i=1,count do
		if Duel.TossCoin(tp,1)==1 then heads=heads+1 end
	end
	Era.AddChannel777Chip(tp,1)
	--59667 Evil★Win Ki-sikil Dealer (2): OPT reroll 1 Tails
	if heads<count and Duel.GetFlagEffect(tp,59667+100000)==0
		and Duel.IsExistingMatchingCard(function(c) return c:IsFaceup() and c:IsCode(59667) and not c:IsDisabled() end,tp,LOCATION_MZONE,0,1,nil) then
		if Duel.SelectYesNo(tp,aux.Stringid(59667,1)) then
			Duel.RegisterFlagEffect(tp,59667+100000,RESET_PHASE+PHASE_END,0,1)
			if Duel.TossCoin(tp,1)==1 then heads=heads+1 end
		end
	end
	--59669 The Evil★Wins! (1): OPT treat 1 Tails as Heads
	if heads<count and Duel.GetFlagEffect(tp,59669+100000)==0
		and Duel.IsExistingMatchingCard(function(c) return c:IsFaceup() and c:IsCode(59669) and not c:IsDisabled() end,tp,LOCATION_MZONE,0,1,nil) then
		if Duel.SelectYesNo(tp,aux.Stringid(59669,0)) then
			Duel.RegisterFlagEffect(tp,59669+100000,RESET_PHASE+PHASE_END,0,1)
			heads=heads+1
		end
	end
	--99674 Double Up★Challenge Ki-sikil pass: OPT (shared with Lil-la pass) treat 1 Tails as Heads
	if heads<count and Duel.GetFlagEffect(tp,ERA_FLAG_LIVEWIN_KISIKIL_PASS)>0 and Duel.GetFlagEffect(tp,99674+100000)==0 then
		if Duel.SelectYesNo(tp,aux.Stringid(99674,1)) then
			Duel.RegisterFlagEffect(tp,99674+100000,RESET_PHASE+PHASE_END,0,1)
			heads=heads+1
		end
	end
	return heads
end

---Rolls `count` dice (1..3) for a Live☆Win card effect.
---Adds 1 Chip Counter to 79674, then applies 59668 (OPT reroll 1 die), 59669 (OPT treat all rolls <=3 as 7),
---and 99674 Lil-la pass (OPT shared with Ki-sikil pass: treat all rolls <=3 as 7). Returns table of results.
function Era.LiveWinDice(tp,count,src)
	local res={}
	for i=1,count do
		res[i]=Duel.TossDice(tp,1)
	end
	Era.AddChannel777Chip(tp,1)
	--59668 Evil★Win Lil-la Dealer (2): OPT reroll 1 die
	if Duel.GetFlagEffect(tp,59668+100000)==0
		and Duel.IsExistingMatchingCard(function(c) return c:IsFaceup() and c:IsCode(59668) and not c:IsDisabled() end,tp,LOCATION_MZONE,0,1,nil) then
		if Duel.SelectYesNo(tp,aux.Stringid(59668,1)) then
			Duel.RegisterFlagEffect(tp,59668+100000,RESET_PHASE+PHASE_END,0,1)
			local idx=1
			if count>1 then
				--Pick the lowest die (or let player choose if needed; lowest <=3 is optimal)
				local best=1
				for i=2,count do
					if res[i]<res[best] then best=i end
				end
				idx=best
			end
			res[idx]=Duel.TossDice(tp,1)
		end
	end
	local function hasLow()
		for i=1,count do if res[i]<=3 then return true end end
		return false
	end
	--59669 The Evil★Wins! (1): OPT treat all rolls <=3 as 7
	if hasLow() and Duel.GetFlagEffect(tp,59669+100000)==0
		and Duel.IsExistingMatchingCard(function(c) return c:IsFaceup() and c:IsCode(59669) and not c:IsDisabled() end,tp,LOCATION_MZONE,0,1,nil) then
		if Duel.SelectYesNo(tp,aux.Stringid(59669,1)) then
			Duel.RegisterFlagEffect(tp,59669+100000,RESET_PHASE+PHASE_END,0,1)
			for i=1,count do if res[i]<=3 then res[i]=7 end end
		end
	end
	--99674 Double Up★Challenge Lil-la pass: OPT (shared with Ki-sikil pass) treat all rolls <=3 as 7
	if hasLow() and Duel.GetFlagEffect(tp,ERA_FLAG_LIVEWIN_LILLA_PASS)>0 and Duel.GetFlagEffect(tp,99674+100000)==0 then
		if Duel.SelectYesNo(tp,aux.Stringid(99674,2)) then
			Duel.RegisterFlagEffect(tp,99674+100000,RESET_PHASE+PHASE_END,0,1)
			for i=1,count do if res[i]<=3 then res[i]=7 end end
		end
	end
	return res
end

---Sex-Patron (45.性獄神) helpers
function Era.IsSexPatronWorldFemale(c)
	return c:IsType(TYPE_MONSTER) and (c:IsSetCard(SET_ARTMAGE) or c:IsSetCard(SET_DOOMZ) or c:IsSetCard(SET_ELFNOTE)) and Era.IsFemale(c)
end
function Era.SexPatronDuelistDoer(tp,fallback)
	local g=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and tc:IsSetCard(SET_SEX_PATRON_DUELIST) end,tp,LOCATION_MZONE,0,nil)
	if #g>0 then return g:GetFirst() end
	g=Duel.GetMatchingGroup(Era.MaleFilter,tp,LOCATION_MZONE,0,nil)
	if #g>0 then return g:GetFirst() end
	return fallback
end
function Era.CanSpawnSexPatronDuelist(tp)
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsPlayerCanSpecialSummonMonster(tp,666,SET_SEX_PATRON,TYPE_MONSTER+TYPE_NORMAL+TYPE_TUNER+TYPE_TOKEN,2000,2000,4,RACE_WARRIOR,ATTRIBUTE_LIGHT)
end
function Era.SpawnSexPatronDuelist(tp)
	if not Era.CanSpawnSexPatronDuelist(tp) then return nil end
	local tk=Duel.CreateToken(tp,666)
	if Duel.SpecialSummon(tk,0,tp,tp,false,false,POS_FACEUP)>0 then
		return tk
	end
	return nil
end

---Lewd Dragonmaid (13.ルードラゴンメイド) shared helpers
function Era.IsDragonmaidAwakened(c)
	return c and c:GetFlagEffect(ERA_FLAG_DRAGONMAID_AWAKENED)>0
end

---Registers the shared Lewd Dragonmaid Xyz mechanics on c:
---  - Always treated as a "Dragonmaid" card even while storing a captured monster's identity
---  - Alt Xyz Summon (HOPT, Main Phase, LP > lpCost): attach 1 face-up attr Dragon on either field (except code id)
---    as Xyz Material (preserving any overlay materials), take lpCost LP damage, Xyz Summon in Defense Position.
---    If mat is awakenId, marks Awakened; if mat is not in ownIds, stores mat's character identity.
---  - ③ Continuous: cannot be Tributed for a Tribute Summon or used as Fusion/Synchro/Xyz/Link Material.
function Era.InitLewdDragonmaid(c,id,attr,lpCost,ownIds,awakenId)
	c:EnableReviveLimit()
	--Always treated as a "Dragonmaid" card even while copying a captured monster's name
	local es=Effect.CreateEffect(c)
	es:SetType(EFFECT_TYPE_SINGLE)
	es:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	es:SetCode(EFFECT_ADD_SETCODE)
	es:SetValue(SET_DRAGONMAID)
	c:RegisterEffect(es)
	--Alt Xyz Summon from Extra Deck (1/turn per card name)
	local e0=Effect.CreateEffect(c)
	e0:SetDescription(aux.Stringid(id,0))
	e0:SetCategory(CATEGORY_DAMAGE+CATEGORY_SPECIAL_SUMMON)
	e0:SetType(EFFECT_TYPE_IGNITION)
	e0:SetRange(LOCATION_EXTRA)
	e0:SetCountLimit(1,id+200000)
	local function matfilter(tc,tp,sc)
		return tc:IsFaceup() and tc:IsRace(RACE_DRAGON) and tc:IsAttribute(attr)
			and not tc:IsCode(id) and tc:IsCanBeXyzMaterial(sc)
			and Duel.GetLocationCountFromEx(tp,tp,tc,sc)>0
	end
	e0:SetCondition(function(e,tp,eg,ep,ev,re,r,rp)
		return Duel.GetLP(tp)>lpCost
	end)
	e0:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		local sc=e:GetHandler()
		if chk==0 then return sc:IsCanBeSpecialSummoned(e,SUMMON_TYPE_XYZ,tp,true,false,POS_FACEUP_DEFENSE)
			and Duel.IsExistingMatchingCard(matfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil,tp,sc) end
		Duel.SetOperationInfo(0,CATEGORY_DAMAGE,nil,0,tp,lpCost)
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,sc,1,0,0)
	end)
	e0:SetOperation(function(e,tp,eg,ep,ev,re,r,rp)
		local sc=e:GetHandler()
		if not sc:IsRelateToEffect(e) or Duel.GetLP(tp)<=lpCost then return end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_XMATERIAL)
		local g=Duel.SelectMatchingCard(tp,matfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil,tp,sc)
		local tc=g:GetFirst()
		if not tc then return end
		local matCode=Era.OriginCode(tc)
		local matOwner=Era.OriginOwner(tc)
		local matCtrl=tc:GetControler()
		local rawCode=tc:GetOriginalCode()
		local isOwn=false
		for _,oid in ipairs(ownIds) do
			if rawCode==oid or matCode==oid then isOwn=true break end
		end
		local isAwaken=awakenId and (rawCode==awakenId or matCode==awakenId)
		--Overlay the selected Dragon (and any existing materials under it) onto sc
		local mg=tc:GetOverlayGroup()
		if #mg>0 then
			Duel.Overlay(sc,mg)
		end
		sc:SetMaterial(Group.FromCards(tc))
		Duel.Overlay(sc,Group.FromCards(tc))
		Duel.Damage(tp,lpCost,REASON_EFFECT)
		if Duel.SpecialSummon(sc,SUMMON_TYPE_XYZ,tp,tp,true,false,POS_FACEUP_DEFENSE)>0 then
			sc:CompleteProcedure()
			if isAwaken then
				sc:RegisterFlagEffect(ERA_FLAG_DRAGONMAID_AWAKENED,RESET_EVENT+RESETS_STANDARD,EFFECT_FLAG_CLIENT_HINT,1,0,0)
			end
			if not isOwn then
				Era.SetStoredCharacter(sc,sc,matCode,matOwner)
			end
			if isOwn and matCtrl==tp then
				Era.Trigger(sc,"summon_self",sc,0,sc)
			else
				Era.Trigger(sc,"summon_other",sc,0,sc)
			end
		end
	end)
	c:RegisterEffect(e0)
	--③ Cannot be Tributed for a Tribute Summon or used as Extra Deck material
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_SINGLE)
	e3:SetProperty(EFFECT_FLAG_SINGLE_RANGE+EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCode(EFFECT_UNRELEASABLE_SUM)
	e3:SetValue(1)
	c:RegisterEffect(e3)
	for _,code in ipairs({EFFECT_CANNOT_BE_FUSION_MATERIAL,EFFECT_CANNOT_BE_SYNCHRO_MATERIAL,EFFECT_CANNOT_BE_XYZ_MATERIAL,EFFECT_CANNOT_BE_LINK_MATERIAL}) do
		local em=Effect.CreateEffect(c)
		em:SetType(EFFECT_TYPE_SINGLE)
		em:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
		em:SetCode(code)
		em:SetValue(1)
		c:RegisterEffect(em)
	end
end

---ERARgOS helpers
---True when c is a Continuous Trap that can Special Summon itself as a monster.
function Era.IsTrapMonster(c)
	if not (c and c:IsType(TYPE_TRAP) and c:IsType(TYPE_CONTINUOUS)) then return false end
	if c:IsSetCard(SET_ARGOSTARS) then return true end
	return c:GetOriginalLevel()>0
end

---Sets tc into tp's Spell & Trap Zone; if tc is an Argostars Continuous Trap, fires the locker-room
---training event and enables same-turn activation when its linked character has Affection/Submission.
function Era.ArgostarsSetTrap(source,tc,tp)
	if not tc or Duel.SSet(tp,tc)==0 then return false end
	if tc:IsSetCard(SET_ARGOSTARS) and tc:IsType(TYPE_TRAP) and tc:IsType(TYPE_CONTINUOUS) then
		Era.Trigger(source,"train",tc,0,source)
		if Era.Get("argostars_fallen",tp,Era.OriginCode(tc))>=1 then
			local e1=Effect.CreateEffect(source)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetCode(EFFECT_TRAP_ACT_IN_SET_TURN)
			e1:SetProperty(EFFECT_FLAG_SET_AVAILABLE)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e1)
		end
	end
	return true
end

-- Trinity General School. Use the same cost and timing rules across all four clubs.
Era.Trinity={}
local tr=Era.Trinity
tr.extra=TYPE_SYNCHRO+TYPE_XYZ+TYPE_LINK+TYPE_FUSION
tr.trigger=EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O
tr.watch=EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O
function tr.effect(c,slot,kind,event,range,op,check,condition,cost,flags,limit)
	local e=Effect.CreateEffect(c)
	local id=c:GetOriginalCode()
	e:SetDescription(aux.Stringid(id,slot-1))
	e:SetType(kind)
	if event then e:SetCode(event) end
	if range then e:SetRange(range) end
	if limit~=false then e:SetCountLimit(1,limit or id+(slot-1)*100000) end
	if not flags and (kind==tr.trigger or kind==tr.watch) then flags=EFFECT_FLAG_DELAY end
	if flags then e:SetProperty(flags) end
	if condition then e:SetCondition(condition) end
	if cost then e:SetCost(cost) end
	if check then
		e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
			if chk==0 then return check(e,tp,eg,ep,ev,re,r,rp) end
		end)
	end
	if op then e:SetOperation(op) end
	return e
end
function tr.apply(source,tc,code,value,reset)
	local e=Effect.CreateEffect(source)
	e:SetType(EFFECT_TYPE_SINGLE)
	e:SetCode(code)
	if value then e:SetValue(value) end
	e:SetReset(reset or (RESET_EVENT+RESETS_STANDARD))
	tc:RegisterEffect(e)
end
function tr.negate(c,tc)
	tr.apply(c,tc,EFFECT_DISABLE)
	tr.apply(c,tc,EFFECT_DISABLE_EFFECT)
end
function tr.returnLater(c,tc,tp)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e:SetCode(EVENT_PHASE+PHASE_END)
	e:SetReset(RESET_PHASE+PHASE_END)
	e:SetCountLimit(1)
	e:SetLabelObject(tc)
	e:SetOperation(function(e)
		local m=e:GetLabelObject()
		if m:IsRelateToEffect(e) and m:IsLocation(LOCATION_MZONE) then
			Duel.SendtoDeck(m,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)
		end
	end)
	tc:CreateEffectRelation(e)
	Duel.RegisterEffect(e,tp)
end
function tr.lock(c,tp,byCost)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_FIELD)
	e:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
	e:SetTargetRange(1,0)
	e:SetTarget(function(e,tc)
		if not tc:IsLocation(LOCATION_EXTRA) then return false end
		if not byCost then return not tc:IsRace(RACE_FAIRY) end
		local v=Era.BACost(tc)
		return v~=3 and v~=6 and v~=9
	end)
	e:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(e,tp)
end
function tr.search(tp,filter)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,filter,tp,LOCATION_DECK,0,1,1,nil)
	if #g==0 or Duel.SendtoHand(g,nil,REASON_EFFECT)==0 then return false end
	Duel.ConfirmCards(1-tp,g)
	return true
end
function tr.nonExtra(c) return c:GetOriginalType()&tr.extra==0 end
function tr.fromGY(c) return c:IsSummonLocation(LOCATION_GRAVE) end
function tr.hasRevival(e,tp,eg) return eg:IsExists(tr.fromGY,1,nil) end
function tr.canSelf(e,tp)
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and e:GetHandler():IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function tr.self(e,tp)
	local c=e:GetHandler()
	return c:IsRelateToEffect(e) and Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)>0
end
function tr.bounce(c)
	return c:IsFaceup() and (c:IsCode(65908) or c:IsType(TYPE_MONSTER) and c:IsLevel(3))
		and c:IsAbleToHandAsCost()
end
function tr.bounceCost(e,tp,eg,ep,ev,re,r,rp,chk)
	local filter=function(c) return tr.bounce(c) and Duel.GetMZoneCount(tp,c)>0 end
	if chk==0 then return Duel.IsExistingMatchingCard(filter,tp,LOCATION_ONFIELD,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RTOHAND)
	Duel.SendtoHand(Duel.SelectMatchingCard(tp,filter,tp,LOCATION_ONFIELD,0,1,1,nil),nil,REASON_COST)
end
function tr.sister(c)
	c:RegisterEffect(tr.effect(c,1,EFFECT_TYPE_IGNITION,nil,LOCATION_HAND,tr.self,
		function(e,tp) return e:GetHandler():IsCanBeSpecialSummoned(e,0,tp,false,false) end,nil,tr.bounceCost))
end
function tr.tea(c)
	c:EnableReviveLimit()
	local function material(tc) return tc:IsFusionSetCard(Era.SET_TRINITY) end
	aux.AddFusionProcMix(c,true,true,function(tc) return material(tc) and tc:IsFusionType(tr.extra) end,material,material)
end
function tr.types(tp,both)
	local loc=LOCATION_ONFIELD+LOCATION_GRAVE
	local n=0
	local function check(c,t) return (c:IsLocation(LOCATION_GRAVE) or c:IsFaceup()) and c:GetOriginalType()&t~=0 end
	for _,t in ipairs({TYPE_SYNCHRO,TYPE_XYZ,TYPE_LINK}) do
		if Duel.IsExistingMatchingCard(check,tp,loc,both and loc or 0,1,nil,t) then n=n+1 end
	end
	return n
end
function tr.fusionSummoned(e) return e:GetHandler():IsSummonType(SUMMON_TYPE_FUSION) end
function tr.place(c,tp)
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 or not Duel.MoveToField(c,tp,tp,LOCATION_SZONE,POS_FACEUP,true) then return false end
	tr.apply(c,c,EFFECT_CHANGE_TYPE,TYPE_SPELL+TYPE_CONTINUOUS,RESET_EVENT+RESETS_STANDARD+RESET_MSCHANGE)
	return true
end
function tr.placeCost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0 end
	tr.place(e:GetHandler(),tp)
end
function tr.fusionOptions(e,tp,loc)
	local mats=Duel.GetMatchingGroup(function(c)
		return c:IsCanBeFusionMaterial() and not c:IsImmuneToEffect(e)
	end,tp,loc+LOCATION_MZONE,0,nil)
	local options=Duel.GetMatchingGroup(function(c)
		return c:IsType(TYPE_FUSION) and c:IsSetCard(Era.SET_TEAPARTY)
			and c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_FUSION,tp,false,false)
			and c:CheckFusionMaterial(mats,nil,tp)
	end,tp,LOCATION_EXTRA,0,nil)
	return options,mats
end
function tr.fuse(e,tp,loc)
	local options,mats=tr.fusionOptions(e,tp,loc)
	if #options==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local tc=options:Select(tp,1,1,nil):GetFirst()
	local g=Duel.SelectFusionMaterial(tp,tc,mats,nil,tp)
	if #g==0 then return end
	local all=g:IsExists(Card.IsType,1,nil,TYPE_SYNCHRO) and g:IsExists(Card.IsType,1,nil,TYPE_XYZ)
		and g:IsExists(Card.IsType,1,nil,TYPE_LINK)
	tc:SetMaterial(g)
	Duel.SendtoGrave(g,REASON_EFFECT+REASON_MATERIAL+REASON_FUSION)
	Duel.BreakEffect()
	if Duel.SpecialSummon(tc,SUMMON_TYPE_FUSION,tp,tp,false,false,POS_FACEUP)>0 then
		tc:CompleteProcedure()
		return all
	end
end

--Waterkin (淫歌水眷 / 水眷淫装) shared equip helpers
function Era.WaterKinEquipFilter(c)
	return c:IsSetCard(SET_WATERKIN_LEWDGEAR) and c:IsType(TYPE_SPELL) and not c:IsForbidden()
end

function Era.WaterKinCountEquipped(c)
	if not c or not c:IsFaceup() then return 0 end
	return c:GetEquipGroup():FilterCount(function(ec)
		return ec:IsFaceup() and ec:IsSetCard(SET_WATERKIN_LEWDGEAR) and ec:IsType(TYPE_SPELL)
	end,nil)
end

-- The core blocks activated Spell effects under EFFECT_CHANGE_TYPE. Keep the
-- same Equip Spell type via individual bits for the three active Lewdgear.
local function enableWaterKinEquipActions(ec)
	local id=ec:GetOriginalCode()
	if id~=51961 and id~=51964 and id~=51965 then return end
	local change=ec:IsHasEffect(EFFECT_CHANGE_TYPE)
	if not change or change:GetOwner()~=ec or change:GetValue()~=TYPE_SPELL+TYPE_EQUIP then return end
	change:Reset()
	local add=Effect.CreateEffect(ec)
	add:SetType(EFFECT_TYPE_SINGLE)
	add:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	add:SetCode(EFFECT_ADD_TYPE)
	add:SetValue(TYPE_EQUIP)
	add:SetReset(RESET_EVENT+RESETS_STANDARD)
	ec:RegisterEffect(add)
	local remove=add:Clone()
	remove:SetCode(EFFECT_REMOVE_TYPE)
	remove:SetValue(TYPE_QUICKPLAY)
	ec:RegisterEffect(remove)
end

function Era.WaterKinEquip(tp,tc,ec,fromActive)
	if not tc or not tc:IsFaceup() or not tc:IsLocation(LOCATION_MZONE) then return false end
	if not ec or ec:IsForbidden() then return false end
	if not fromActive and Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return false end
	if fromActive then ec:CancelToGrave() end
	if not Duel.Equip(tp,ec,tc,true) then return false end
	enableWaterKinEquipActions(ec)
	local e1=Effect.CreateEffect(tc)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetCode(EFFECT_EQUIP_LIMIT)
	e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	e1:SetReset(RESET_EVENT+RESETS_STANDARD)
	e1:SetLabelObject(tc)
	e1:SetValue(function(e,c) return c==e:GetLabelObject() end)
	ec:RegisterEffect(e1)
	if ec:IsSetCard(SET_WATERKIN_LEWDGEAR) then
		Era.Trigger(ec,"equip",tc)
	end
	return true
end

--Pinzhen (嬪鎮 / 嫔镇) shared helpers
function Era.PinzhenIsNonZombieFemale(c)
	return c and c:IsType(TYPE_MONSTER) and not c:IsRace(RACE_ZOMBIE) and Era.IsFemale(c)
end

function Era.PinzhenLockZombieEx(c,tp)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_FIELD)
	e:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
	e:SetTargetRange(1,0)
	e:SetTarget(function(eff,sc) return sc:IsLocation(LOCATION_EXTRA) and not sc:IsRace(RACE_ZOMBIE) end)
	e:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(e,tp)
end

function Era.PinzhenSendNoTrigger(tc,source)
	if not tc then return false end
	if Duel.SendtoGrave(tc,REASON_RULE)==0 then return false end
	if tc:IsLocation(LOCATION_GRAVE) then
		local e=Effect.CreateEffect(source or tc)
		e:SetType(EFFECT_TYPE_SINGLE)
		e:SetCode(EFFECT_CANNOT_TRIGGER)
		e:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		e:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
		tc:RegisterEffect(e,true)
	end
	return true
end

function Era.PinzhenHasFaceupPot(tp)
	return Duel.IsExistingMatchingCard(function(tc)
		return tc:IsFaceup() and tc:IsCode(99635)
	end,tp,LOCATION_SZONE,0,1,nil)
end

function Era.PinzhenCollectCopiedCodes(tc)
	local list={}
	local seen={}
	if not tc then return list end
	local orig=tc:GetOriginalCode()
	local oc=Era.OriginCode(tc)
	if oc>0 and oc~=orig and not seen[oc] then
		seen[oc]=true
		list[#list+1]=oc
	end
	local extra=Era._pinzhenExtra and Era._pinzhenExtra[tc]
	if extra then
		for _,code in ipairs(extra) do
			if code>0 and code~=orig and not seen[code] then
				seen[code]=true
				list[#list+1]=code
			end
		end
	end
	return list
end

function Era.PinzhenHasCode(tc,code)
	if not tc or not code or code<=0 then return false end
	if tc:IsCode(code) or tc:GetOriginalCode()==code or Era.OriginCode(tc)==code then return true end
	local extra=Era._pinzhenExtra and Era._pinzhenExtra[tc]
	if extra then
		for _,v in ipairs(extra) do
			if v==code then return true end
		end
	end
	return false
end

function Era.PinzhenApplyStored(sc,source,primaryCode,primaryOwner,extraCodes)
	if not sc then return end
	local ownCode=sc:GetOriginalCode()
	if primaryCode and primaryCode>0 and primaryCode~=ownCode then
		Era.SetStoredCharacter(sc,source or sc,primaryCode,primaryOwner or sc:GetOwner())
	end
	--Keep own printed name & Pinzhen setcode across all zones
	local eOwn=Effect.CreateEffect(source or sc)
	eOwn:SetType(EFFECT_TYPE_SINGLE)
	eOwn:SetProperty(EFFECT_FLAG_SINGLE_RANGE+EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	eOwn:SetCode(EFFECT_ADD_CODE)
	eOwn:SetRange(LOCATION_MZONE+LOCATION_SZONE+LOCATION_HAND+LOCATION_GRAVE+LOCATION_REMOVED+LOCATION_EXTRA+LOCATION_DECK)
	eOwn:SetValue(ownCode)
	eOwn:SetReset(0)
	sc:RegisterEffect(eOwn,true)
	local eSet=Effect.CreateEffect(source or sc)
	eSet:SetType(EFFECT_TYPE_SINGLE)
	eSet:SetProperty(EFFECT_FLAG_SINGLE_RANGE+EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	eSet:SetCode(EFFECT_ADD_SETCODE)
	eSet:SetRange(LOCATION_MZONE+LOCATION_SZONE+LOCATION_HAND+LOCATION_GRAVE+LOCATION_REMOVED+LOCATION_EXTRA+LOCATION_DECK)
	eSet:SetValue(SET_PINZHEN)
	eSet:SetReset(0)
	sc:RegisterEffect(eSet,true)
	--Add all extra inherited names (e.g. Talong inheriting all 2 or 3 materials' copied names)
	local saved={}
	local seen={[ownCode]=true}
	if primaryCode and primaryCode>0 then seen[primaryCode]=true end
	if extraCodes then
		for _,code in ipairs(extraCodes) do
			if code and code>0 and not seen[code] then
				seen[code]=true
				saved[#saved+1]=code
				local eAdd=Effect.CreateEffect(source or sc)
				eAdd:SetType(EFFECT_TYPE_SINGLE)
				eAdd:SetProperty(EFFECT_FLAG_SINGLE_RANGE+EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
				eAdd:SetCode(EFFECT_ADD_CODE)
				eAdd:SetRange(LOCATION_MZONE+LOCATION_SZONE+LOCATION_HAND+LOCATION_GRAVE+LOCATION_REMOVED+LOCATION_EXTRA+LOCATION_DECK)
				eAdd:SetValue(code)
				eAdd:SetReset(0)
				sc:RegisterEffect(eAdd,true)
			end
		end
	end
	Era._pinzhenExtra=Era._pinzhenExtra or {}
	Era._pinzhenExtra[sc]=saved
end

function Era.PinzhenReviveVessel(source,tc,tp)
	if not tc or Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return false end
	if not Duel.SpecialSummonStep(tc,0,tp,tp,false,false,POS_FACEUP) then return false end
	local e1=Effect.CreateEffect(source)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetCode(EFFECT_DISABLE)
	e1:SetReset(RESET_EVENT+RESETS_STANDARD)
	tc:RegisterEffect(e1,true)
	local e2=Effect.CreateEffect(source)
	e2:SetType(EFFECT_TYPE_SINGLE)
	e2:SetCode(EFFECT_DISABLE_EFFECT)
	e2:SetValue(RESET_TURN_SET)
	e2:SetReset(RESET_EVENT+RESETS_STANDARD)
	tc:RegisterEffect(e2,true)
	local e3=Effect.CreateEffect(source)
	e3:SetType(EFFECT_TYPE_SINGLE)
	e3:SetCode(EFFECT_SET_ATTACK_FINAL)
	e3:SetValue(0)
	e3:SetReset(RESET_EVENT+RESETS_STANDARD)
	tc:RegisterEffect(e3,true)
	local e4=Effect.CreateEffect(source)
	e4:SetType(EFFECT_TYPE_SINGLE)
	e4:SetCode(EFFECT_SET_DEFENSE_FINAL)
	e4:SetValue(0)
	e4:SetReset(RESET_EVENT+RESETS_STANDARD)
	tc:RegisterEffect(e4,true)
	local e5=Effect.CreateEffect(source)
	e5:SetType(EFFECT_TYPE_SINGLE)
	e5:SetCode(EFFECT_ADD_SETCODE)
	e5:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	e5:SetValue(SET_PINZHEN)
	e5:SetReset(RESET_EVENT+RESETS_STANDARD)
	tc:RegisterEffect(e5,true)
	local e6=Effect.CreateEffect(source)
	e6:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e6:SetCode(EVENT_PHASE+PHASE_END)
	e6:SetRange(LOCATION_MZONE)
	e6:SetCountLimit(1)
	e6:SetProperty(EFFECT_FLAG_IGNORE_IMMUNE)
	e6:SetOperation(function(eff) Duel.Destroy(eff:GetHandler(),REASON_EFFECT) end)
	e6:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
	tc:RegisterEffect(e6,true)
	Duel.SpecialSummonComplete()
	return true
end

--========================================================================
-- EraEcM (Enko Mate / エンコーメイト) shared helpers
--========================================================================
Era.EcM={}
do
	local E=Era.EcM
	local ALL_ZONES=LOCATION_MZONE+LOCATION_SZONE+LOCATION_HAND+LOCATION_GRAVE+LOCATION_REMOVED+LOCATION_EXTRA+LOCATION_DECK

	function E.IsMonsterCard(c)
		return c and c:IsSetCard(SET_ECM) and (c:GetOriginalType()&TYPE_MONSTER)~=0
	end

	function E.IsPendulum(c)
		return c and c:IsSetCard(SET_ECM) and c:IsType(TYPE_PENDULUM) and (c:GetOriginalType()&TYPE_MONSTER)~=0
	end

	function E.IsOriginalEcM(c)
		return c and c:IsOriginalSetCard(SET_ECM)
	end

	function E.RecordHistory(tp,c)
		if not c then return end
		E._history=E._history or {[0]={},[1]={}}
		local h=E._history[tp]
		local code=Era.OriginCode(c)
		local owner=Era.OriginOwner(c)
		table.insert(h,1,{owner=owner,code=code,card=c})
		while #h>3 do table.remove(h) end
	end

	function E.TriggerExSex(tp,targetCard,malePartner)
		if not targetCard then return end
		Era.NotifyCards(tp,malePartner,{targetCard})
		if malePartner then
			Stage.Notify("duel:79725:male_sex",tp,Era.OriginCode(malePartner),0,1,
				Era.OriginOwner(targetCard),Era.OriginCode(targetCard))
		else
			E.RecordHistory(tp,targetCard)
			Stage.Notify("duel:79720:ex_sex",tp,0,0,1,
				Era.OriginOwner(targetCard),Era.OriginCode(targetCard))
		end
	end

	function E.EnsureFieldBuffs(tp,source)
		E._buffInstalled=E._buffInstalled or {}
		if E._buffInstalled[tp] then return end
		E._buffInstalled[tp]=true
		E._atkBuff=E._atkBuff or {[0]={},[1]={}}
		E._immBuff=E._immBuff or {[0]={},[1]={}}
		E._extraAtk=E._extraAtk or {[0]={},[1]={}}

		local eAtk=Effect.CreateEffect(source)
		eAtk:SetType(EFFECT_TYPE_FIELD)
		eAtk:SetCode(EFFECT_UPDATE_ATTACK)
		eAtk:SetTargetRange(LOCATION_MZONE,0)
		eAtk:SetTarget(function(e,c)
			local t=E._atkBuff[tp]
			return t and (t[c:GetOriginalCode()] or t[c:GetCode()] or 0)>0
		end)
		eAtk:SetValue(function(e,c)
			local t=E._atkBuff[tp]
			local n=(t and (t[c:GetOriginalCode()] or t[c:GetCode()])) or 0
			return n*1000
		end)
		Duel.RegisterEffect(eAtk,tp)

		local eImm=Effect.CreateEffect(source)
		eImm:SetType(EFFECT_TYPE_FIELD)
		eImm:SetCode(EFFECT_IMMUNE_EFFECT)
		eImm:SetTargetRange(LOCATION_MZONE,0)
		eImm:SetTarget(function(e,c)
			local t=E._immBuff[tp]
			return t and ((t[c:GetOriginalCode()] or t[c:GetCode()] or 0)~=0)
		end)
		eImm:SetValue(function(e,te)
			if not te or te:GetOwnerPlayer()==tp then return false end
			local c=e:GetHandler()
			local t=E._immBuff[tp]
			local mask=(t and (t[c:GetOriginalCode()] or t[c:GetCode()])) or 0
			if (mask&1)~=0 and te:IsActiveType(TYPE_MONSTER) then return true end
			if (mask&2)~=0 and te:IsActiveType(TYPE_SPELL) then return true end
			if (mask&4)~=0 and te:IsActiveType(TYPE_TRAP) then return true end
			return false
		end)
		Duel.RegisterEffect(eImm,tp)

		local eExtra=Effect.CreateEffect(source)
		eExtra:SetType(EFFECT_TYPE_FIELD)
		eExtra:SetCode(EFFECT_EXTRA_ATTACK)
		eExtra:SetTargetRange(LOCATION_MZONE,0)
		eExtra:SetTarget(function(e,c)
			local t=E._extraAtk[tp]
			return t and (t[c:GetOriginalCode()] or t[c:GetCode()] or 0)>0
		end)
		eExtra:SetValue(function(e,c)
			local t=E._extraAtk[tp]
			return (t and (t[c:GetOriginalCode()] or t[c:GetCode()])) or 0
		end)
		Duel.RegisterEffect(eExtra,tp)
	end

	function E.AddExtraAttack(tp,code,source)
		if not code or code<=0 then return end
		E.EnsureFieldBuffs(tp,source)
		E._extraAtk[tp][code]=(E._extraAtk[tp][code] or 0)+1
	end

	function E.HasSweetHotel(tp)
		return Duel.IsExistingMatchingCard(function(tc)
			return tc:IsFaceup() and tc:IsCode(79722) and not tc:IsDisabled()
		end,tp,LOCATION_FZONE,0,1,nil)
	end

	function E.Powerup(tp,code,source)
		if not code or code<=0 or not E.HasSweetHotel(tp) then return end
		E.EnsureFieldBuffs(tp,source)
		local mask=E._immBuff[tp][code] or 0
		local cands={0}
		if (mask&7)~=7 then cands[#cands+1]=1 end
		if Duel.GetFieldGroupCount(1-tp,LOCATION_DECK,0)>0 then cands[#cands+1]=2 end
		E._rng=(E._rng or 0)+1
		local seed=Duel.GetTurnCount()+Duel.GetFieldGroupCount(tp,0xff,0xff)+code+E._rng
		local pick=cands[(seed%#cands)+1]
		if pick==0 then
			E._atkBuff[tp][code]=(E._atkBuff[tp][code] or 0)+1
		elseif pick==1 then
			local bits={}
			if (mask&1)==0 then bits[#bits+1]=1 end
			if (mask&2)==0 then bits[#bits+1]=2 end
			if (mask&4)==0 then bits[#bits+1]=4 end
			local bit=bits[((seed+7)%#bits)+1]
			E._immBuff[tp][code]=mask|bit
		elseif pick==2 then
			local ct=math.min(5,Duel.GetFieldGroupCount(1-tp,LOCATION_DECK,0))
			if ct>0 then
				Duel.ConfirmDecktop(1-tp,ct)
				local g=Duel.GetDecktopGroup(1-tp,ct):Filter(function(tc)
					return tc:IsType(TYPE_MONSTER) and Era.IsFemale(tc)
				end,nil)
				if #g>0 and Duel.SelectYesNo(tp,aux.Stringid(79722,1)) then
					Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
					local sg=g:Select(tp,1,1,nil)
					if #sg>0 then
						E.SendToMyExtra(sg:GetFirst(),tp,REASON_EFFECT,false,source)
					end
				end
				Duel.ShuffleDeck(1-tp)
			end
		end
	end

	function E.RegisterPendulumSummon(c,id)
		local e=Effect.CreateEffect(c)
		e:SetDescription(aux.Stringid(59690,0))
		e:SetCategory(CATEGORY_SPECIAL_SUMMON)
		e:SetType(EFFECT_TYPE_IGNITION)
		e:SetRange(LOCATION_SZONE)
		e:SetCountLimit(1,id+100000)
		e:SetCondition(function(eff) return eff:GetHandler():IsFaceup() end)
		e:SetTarget(function(eff,tp,eg,ep,ev,re,r,rp,chk)
			local function spf(tc)
				if not (tc:IsType(TYPE_MONSTER) and Era.IsFemale(tc)) then return false end
				if tc:IsLocation(LOCATION_EXTRA) then
					return tc:IsFaceup() and Era.GetLocationCountFromExFree(tp,tp,nil,tc)>0
						and tc:IsCanBeSpecialSummoned(eff,0,tp,false,false)
				end
				return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
					and tc:IsCanBeSpecialSummoned(eff,0,tp,false,false)
			end
			if chk==0 then return Duel.IsExistingMatchingCard(spf,tp,LOCATION_HAND+LOCATION_EXTRA,0,1,nil) end
			Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_HAND+LOCATION_EXTRA)
		end)
		e:SetOperation(function(eff,tp)
			local function spf(tc)
				if not (tc:IsType(TYPE_MONSTER) and Era.IsFemale(tc)) then return false end
				if tc:IsLocation(LOCATION_EXTRA) then
					return tc:IsFaceup() and Era.GetLocationCountFromExFree(tp,tp,nil,tc)>0
						and tc:IsCanBeSpecialSummoned(eff,0,tp,false,false)
				end
				return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
					and tc:IsCanBeSpecialSummoned(eff,0,tp,false,false)
			end
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
			local g=Duel.SelectMatchingCard(tp,spf,tp,LOCATION_HAND+LOCATION_EXTRA,0,1,1,nil)
			local tc=g:GetFirst()
			if not tc then return end
			if not E.IsPendulum(tc) then
				E.Rewrite(tc,tp,eff:GetHandler())
			end
			Era.SpecialSummonFromExFree(tc,0,tp,tp,false,false,POS_FACEUP)
		end)
		c:RegisterEffect(e,true)
		return e
	end

	function E.RegisterExtraTrigger(c,id,customTarget,customOp)
		local function stf(tc)
			return tc:IsSetCard(SET_ECM) and tc:IsType(TYPE_SPELL+TYPE_TRAP) and tc:IsAbleToHand()
		end
		local e=Effect.CreateEffect(c)
		e:SetDescription(aux.Stringid(59690,2))
		e:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
		e:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
		e:SetProperty(EFFECT_FLAG_DELAY)
		e:SetCode(EVENT_TO_DECK)
		e:SetRange(LOCATION_EXTRA)
		e:SetCountLimit(1,id+200000)
		e:SetCondition(function(eff,tp)
			local h=eff:GetHandler()
			return h:IsFaceup() and h:IsLocation(LOCATION_EXTRA) and h:IsControler(tp)
		end)
		e:SetCost(function(eff,tp,eg,ep,ev,re,r,rp,chk)
			if chk==0 then return Duel.CheckLPCost(tp,1000) end
			Duel.PayLPCost(tp,1000)
		end)
		e:SetTarget(customTarget or function(eff,tp,eg,ep,ev,re,r,rp,chk)
			if chk==0 then return Duel.IsExistingMatchingCard(stf,tp,LOCATION_DECK,0,1,nil) end
			Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
		end)
		e:SetOperation(customOp or function(eff,tp)
			local h=eff:GetHandler()
			E.TriggerExSex(tp,h)
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
			local g=Duel.SelectMatchingCard(tp,stf,tp,LOCATION_DECK,0,1,1,nil)
			if #g>0 then
				Duel.SendtoHand(g,nil,REASON_EFFECT)
				Duel.ConfirmCards(1-tp,g)
			end
			E.Powerup(tp,h:GetOriginalCode(),h)
		end)
		c:RegisterEffect(e,true)
		return e
	end

	function E.Rewrite(c,tp,source)
		if not c or (c:GetOriginalType()&TYPE_MONSTER)==0 then return false end
		c:TransferOwnership(tp)
		if E.IsOriginalEcM(c) then return true end
		E._rewritten=E._rewritten or {}
		if E._rewritten[c] then return true end
		local wasPendulum=c:IsType(TYPE_PENDULUM)
		c:GrantPendulum(1,1)
		local src=source or c
		c:RegisterFlagEffect(ERA_FLAG_ART_HOST,0,EFFECT_FLAG_CANNOT_DISABLE,1,79720)
		local eSet=Effect.CreateEffect(src)
		eSet:SetType(EFFECT_TYPE_SINGLE)
		eSet:SetProperty(EFFECT_FLAG_SINGLE_RANGE+EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
		eSet:SetCode(EFFECT_ADD_SETCODE)
		eSet:SetRange(ALL_ZONES)
		eSet:SetValue(SET_ECM)
		eSet:SetReset(0)
		c:RegisterEffect(eSet,true)
		if not wasPendulum then
			Era.EnablePendulumAttribute(c)
		end
		local cid=c:GetOriginalCode()
		E.RegisterPendulumSummon(c,cid)
		local eNeg=Effect.CreateEffect(src)
		eNeg:SetDescription(aux.Stringid(79720,1))
		eNeg:SetCategory(CATEGORY_NEGATE+CATEGORY_DESTROY)
		eNeg:SetType(EFFECT_TYPE_QUICK_O)
		eNeg:SetCode(EVENT_CHAINING)
		eNeg:SetProperty(EFFECT_FLAG_DAMAGE_STEP+EFFECT_FLAG_DAMAGE_CAL)
		eNeg:SetRange(LOCATION_SZONE)
		eNeg:SetCountLimit(1)
		eNeg:SetCondition(function(eff,p,eg,ep,ev,re,r,rp)
			if ep==p or not Duel.IsChainNegatable(ev) then return false end
			local rc=re:GetHandler()
			local h=eff:GetHandler()
			return h:IsFaceup() and rc and (h:SharesSetCard(rc,SET_ECM) or h:SharesSetCard(rc))
		end)
		eNeg:SetTarget(function(eff,p,eg,ep,ev,re,r,rp,chk)
			if chk==0 then return true end
			Duel.SetOperationInfo(0,CATEGORY_NEGATE,eg,1,0,0)
			Duel.SetOperationInfo(0,CATEGORY_DESTROY,eff:GetHandler(),1,0,0)
		end)
		eNeg:SetOperation(function(eff,p,eg,ep,ev)
			local h=eff:GetHandler()
			if Duel.NegateActivation(ev) and h:IsRelateToEffect(eff) then
				Duel.Destroy(h,REASON_EFFECT)
			end
		end)
		c:RegisterEffect(eNeg,true)
		E.RegisterExtraTrigger(c,cid)
		E._rewritten[c]=true
		return true
	end

	function E.SendToMyExtra(c,tp,reason,rewrite,source)
		if not c or (c:GetOriginalType()&TYPE_MONSTER)==0 then return false end
		if rewrite then
			E.Rewrite(c,tp,source)
		else
			c:TransferOwnership(tp)
			if not c:IsType(TYPE_PENDULUM) then
				c:GrantPendulum(1,1)
			end
		end
		return Duel.SendtoExtraP(c,tp,reason or REASON_EFFECT)>0
	end
end

-- Tentacle Palace and Bedroom
Era.Tentacle={}
do
	local T=Era.Tentacle
	T.trigger=EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O
	T.watch=EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O
	T.forced=EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F
	T.reset=RESET_EVENT+RESETS_STANDARD
	T.turn=T.reset+RESET_PHASE+PHASE_END
	T.pool=LOCATION_DECK+LOCATION_GRAVE+LOCATION_REMOVED
	function T.effect(c,n,kind,event,zone,operation,check,condition,cost,flags,limit)
		local e=Effect.CreateEffect(c)
		local id=c:GetOriginalCode()
		e:SetDescription(aux.Stringid(id,n-1))
		e:SetType(kind)
		if event then e:SetCode(event) end
		if zone then e:SetRange(zone) end
		if limit~=false then e:SetCountLimit(1,limit or id+(n-1)*100000) end
		if not flags and (kind==T.trigger or kind==T.watch) then flags=EFFECT_FLAG_DELAY end
		if flags then e:SetProperty(flags) end
		if condition then e:SetCondition(condition) end
		if cost then e:SetCost(cost) end
		if check then
			e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
				if chk==0 then return check(e,tp,eg,ep,ev,re,r,rp) end
			end)
		end
		if operation then e:SetOperation(operation) end
		c:RegisterEffect(e)
		return e
	end
	function T.summon(c,n,operation,check)
		local e=T.effect(c,n,T.trigger,EVENT_SUMMON_SUCCESS,nil,operation,check)
		local e2=e:Clone()
		e2:SetCode(EVENT_SPSUMMON_SUCCESS)
		c:RegisterEffect(e2)
	end
	function T.single(c,code,value,condition,kind)
		local e=Effect.CreateEffect(c)
		e:SetType(kind or EFFECT_TYPE_SINGLE)
		e:SetCode(code)
		if condition then e:SetCondition(condition) end
		if value then e:SetValue(value) end
		c:RegisterEffect(e)
		return e
	end
	function T.apply(c,tc,code,value,reset)
		local e=Effect.CreateEffect(c)
		e:SetType(EFFECT_TYPE_SINGLE)
		e:SetCode(code)
		if value then e:SetValue(value) end
		e:SetReset(reset or T.reset)
		tc:RegisterEffect(e)
		return e
	end
	function T.aura(c,code,range,own,opp,filter,value,condition)
		local e=Effect.CreateEffect(c)
		e:SetType(EFFECT_TYPE_FIELD)
		e:SetCode(code)
		e:SetRange(range)
		e:SetTargetRange(own,opp)
		if filter then e:SetTarget(filter) end
		if value then e:SetValue(value) end
		if condition then e:SetCondition(condition) end
		c:RegisterEffect(e)
	end
	function T.card(c)
		return c:IsSetCard(SET_TENTACLE) and (not c:IsLocation(LOCATION_ONFIELD+LOCATION_REMOVED) or c:IsFaceup())
	end
	function T.monster(c) return T.card(c) and c:IsType(TYPE_MONSTER) end
	function T.palace(tp)
		return Duel.IsExistingMatchingCard(function(c)
			return c:IsFaceup() and (c:IsCode(99700,59702) or
				(c:IsCode(79940) and Era.Get("tentacle_births",tp,0)>50))
		end,tp,LOCATION_FZONE+LOCATION_MZONE,0,1,nil)
	end
	function T.either(tp) return T.palace(tp) or T.palace(1-tp) end
	function T.select(tp,hint,f,own,opp,min,max,except,...)
		Duel.Hint(HINT_SELECTMSG,tp,hint)
		return Duel.SelectMatchingCard(tp,f,tp,own,opp,min,max,except,...)
	end
	function T.add(tp,f,zone,except)
		local g=T.select(tp,HINTMSG_ATOHAND,f,zone,0,1,1,except)
		if #g>0 and Duel.SendtoHand(g,nil,REASON_EFFECT)>0 then Duel.ConfirmCards(1-tp,g) end
	end
	function T.canSelf(e,tp)
		return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and e:GetHandler():IsCanBeSpecialSummoned(e,0,tp,false,false)
	end
	function T.self(e,tp)
		local c=e:GetHandler()
		return c:IsRelateToEffect(e) and T.canSelf(e,tp) and Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)>0
	end
	function T.deploy(c,test,cost)
		T.effect(c,1,EFFECT_TYPE_QUICK_O,EVENT_FREE_CHAIN,LOCATION_HAND+LOCATION_GRAVE,T.self,T.canSelf,
			function(e,tp) return Duel.IsMainPhase() and test(tp) end,cost)
	end
	function T.trap(c)
		T.single(c,EFFECT_TRAP_ACT_IN_HAND,nil,function(e) return T.either(e:GetHandlerPlayer()) end)
	end
	function T.equip(c,tp,tc,host)
		if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 or not host:IsFaceup() or not host:IsLocation(LOCATION_MZONE)
			or not Duel.Equip(tp,tc,host) then return false end
		local e=Effect.CreateEffect(c)
		e:SetType(EFFECT_TYPE_SINGLE)
		e:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		e:SetCode(EFFECT_EQUIP_LIMIT)
		e:SetValue(function(_,other) return other==host end)
		e:SetReset(T.reset)
		tc:RegisterEffect(e)
		return true
	end
	function T.young(c)
		return c:IsCode(79941) and (not c:IsLocation(LOCATION_ONFIELD+LOCATION_REMOVED) or c:IsFaceup())
	end
	function T.canPlace(tp,zone)
		return Duel.GetLocationCount(tp,LOCATION_SZONE)>0 and Duel.IsExistingMatchingCard(T.young,tp,zone,0,1,nil)
	end
	function T.place(tp,zone,count)
		if not T.canPlace(tp,zone) then return 0 end
		local n=math.min(count or 1,Duel.GetLocationCount(tp,LOCATION_SZONE))
		local g=T.select(tp,HINTMSG_TOFIELD,T.young,zone,0,n,n,nil)
		local done=0
		for tc in aux.Next(g) do
			if Duel.MoveToField(tc,tp,tp,LOCATION_SZONE,POS_FACEUP,true) then done=done+1 end
		end
		return done
	end
	function T.sent(e,tp,eg)
		return eg:IsExists(function(c,p) return c:IsCode(79941) and c:IsPreviousControler(p) and c:IsPreviousLocation(LOCATION_ONFIELD) end,1,nil,tp)
	end
	function T.contact(c,n)
		local id=c:GetOriginalCode()
		c:EnableReviveLimit()
		local tentacle=aux.FilterBoolFunction(Card.IsFusionSetCard,SET_TENTACLE)
		if n==1 then
			aux.AddFusionProcFunRep(c,tentacle,2,true)
		else
			aux.AddFusionProcFunFunRep(c,function(tc) return tentacle(tc) and tc:IsType(TYPE_FUSION) end,tentacle,n,n,true)
			local restriction=Effect.CreateEffect(c)
			restriction:SetType(EFFECT_TYPE_SINGLE)
			restriction:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
			restriction:SetCode(EFFECT_SPSUMMON_CONDITION)
			restriction:SetValue(aux.fuslimit)
			c:RegisterEffect(restriction)
		end
		Duel.AddCustomActivityCounter(id,ACTIVITY_SPSUMMON,function(tc)
			return not tc:IsSummonLocation(LOCATION_EXTRA) or tc:IsSetCard(SET_TENTACLE)
		end)
		local function material(tc) return T.young(tc) and tc:IsAbleToGraveAsCost() end
		local e=Effect.CreateEffect(c)
		e:SetType(EFFECT_TYPE_FIELD)
		e:SetCode(EFFECT_SPSUMMON_PROC)
		e:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
		e:SetRange(LOCATION_EXTRA)
		e:SetValue(SUMMON_TYPE_FUSION)
		e:SetCountLimit(1,id+200000)
		e:SetCondition(function(e,sc)
			if sc==nil then return true end
			local tp=sc:GetControler()
			return Duel.GetLocationCountFromEx(tp,tp,nil,sc)>0 and Duel.GetCustomActivityCount(id,tp,ACTIVITY_SPSUMMON)==0
				and Duel.IsExistingMatchingCard(material,tp,LOCATION_SZONE,0,n,nil)
		end)
		e:SetOperation(function(e,tp)
			local g=T.select(tp,HINTMSG_TOGRAVE,material,LOCATION_SZONE,0,n,n,nil)
			Duel.SendtoGrave(g,REASON_COST)
			local lock=Effect.CreateEffect(c)
			lock:SetType(EFFECT_TYPE_FIELD)
			lock:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
			lock:SetProperty(EFFECT_FLAG_PLAYER_TARGET+EFFECT_FLAG_OATH)
			lock:SetTargetRange(1,0)
			lock:SetTarget(function(_,tc) return tc:IsLocation(LOCATION_EXTRA) and not tc:IsSetCard(SET_TENTACLE) end)
			lock:SetReset(RESET_PHASE+PHASE_END)
			Duel.RegisterEffect(lock,tp)
			Era.Trigger(c,"contact",nil,400+n*200)
		end)
		c:RegisterEffect(e)
		if n>1 then
			T.effect(c,1,T.watch,EVENT_PHASE+PHASE_END,LOCATION_MZONE,function(e,tp)
				if T.place(tp,T.pool)>0 then Era.Trigger(c,"nest",nil,n==2 and 600 or 800) end
			end,function(e,tp) return T.canPlace(tp,T.pool) end)
		end
	end
	function T.tribute(c) return T.monster(c) and c:IsReleasable() end
	function T.pay(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(T.tribute,tp,LOCATION_MZONE,0,1,nil) end
		Duel.Release(T.select(tp,HINTMSG_RELEASE,T.tribute,LOCATION_MZONE,0,1,1,nil),REASON_COST)
	end
	function T.negatable(e,tp,eg,ep,ev,re,r,rp)
		return rp==1-tp and Duel.IsChainDisablable(ev)
	end
	function T.deployed(e,tp,eg,ep,ev,re,r,rp)
		return Duel.GetTurnPlayer()==1-tp and Duel.GetAttacker() and Duel.GetAttacker():IsControler(1-tp)
	end
end

-- Slavelswarm and Captivelswarm
Era.Swarm={}
do
local S=Era.Swarm
function S.lswarm(c) return c:IsType(TYPE_MONSTER) and c:IsSetCard(SET_LSWARM) end
function S.add(g,tp)
	if #g>0 and Duel.SendtoHand(g,nil,REASON_EFFECT)>0 then Duel.ConfirmCards(1-tp,g) end
end
function S.change(c,source,code,value,turn)
	local e=Effect.CreateEffect(source)
	e:SetType(EFFECT_TYPE_SINGLE)
	e:SetCode(code)
	e:SetValue(value)
	e:SetReset(RESET_EVENT+RESETS_STANDARD+(turn and RESET_PHASE+PHASE_END or 0))
	c:RegisterEffect(e)
end
function S.trigger(c,code,index,tg,op)
	local e=Effect.CreateEffect(c)
	e:SetDescription(aux.Stringid(c:GetOriginalCode(),index))
	e:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e:SetProperty(EFFECT_FLAG_DELAY)
	e:SetCountLimit(1,c:GetOriginalCode()+index*10000000)
	e:SetCode(code)
	if tg then e:SetTarget(tg) end
	e:SetOperation(op)
	c:RegisterEffect(e)
	if code==EVENT_SUMMON_SUCCESS then
		local ex=e:Clone()
		ex:SetCode(EVENT_SPSUMMON_SUCCESS)
		c:RegisterEffect(ex)
	end
end
function S.lock(c,tp)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_FIELD)
	e:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
	e:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e:SetTargetRange(1,0)
	e:SetTarget(function(_,tc) return tc:IsLocation(LOCATION_EXTRA) and not tc:IsSetCard(SET_LSWARM) end)
	e:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(e,tp)
end
local function anchor(tc) return tc:IsFaceup() and S.lswarm(tc) end
local function synchro(tc,e,tp,lv,mat)
	return tc:IsType(TYPE_SYNCHRO) and tc:IsLevel(lv)
		and Duel.GetLocationCountFromEx(tp,tp,mat,tc)>0
		and tc:IsCanBeSpecialSummoned(e,SUMMON_TYPE_SYNCHRO,tp,false,false)
end
local function lower(tc,e,tp,c)
	return tc:IsFaceup() and not tc:IsType(TYPE_TUNER) and tc:IsAttribute(ATTRIBUTE_DARK)
		and tc:GetLevel()>0 and tc:GetLevel()<c:GetLevel() and tc:IsReleasable()
		and Duel.IsExistingMatchingCard(synchro,tp,LOCATION_EXTRA,0,1,nil,e,tp,c:GetLevel()-tc:GetLevel(),Group.FromCards(c,tc))
end
local function transform(c,tp)
	-- A borrowed starter may have returned to its owner's graveyard as cost.
	Era.Trigger(c,tp==(EraMasterPlayer or 0) and "transform" or "transform_other",c,nil,nil,tp)
end
function S.tuner(c)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_IGNITION)
	e:SetDescription(aux.Stringid(c:GetOriginalCode(),0))
	e:SetRange(LOCATION_HAND+LOCATION_GRAVE)
	e:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e:SetCountLimit(1,c:GetOriginalCode())
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
		if chkc then return chkc:IsControler(tp) and chkc:IsLocation(LOCATION_MZONE) and anchor(chkc) end
		if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
			and Duel.IsExistingTarget(anchor,tp,LOCATION_MZONE,0,1,nil) end
		Duel.SelectTarget(tp,anchor,tp,LOCATION_MZONE,0,1,1,nil)
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,tp,c:GetLocation())
	end)
	e:SetOperation(function(e,tp)
		local tc=Duel.GetFirstTarget()
		local grave=c:IsLocation(LOCATION_GRAVE)
		if not c:IsRelateToEffect(e) or Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)==0 then return end
		if grave then S.change(c,c,EFFECT_LEAVE_FIELD_REDIRECT,LOCATION_REMOVED) end
		if tc and tc:IsRelateToEffect(e) and tc:IsFaceup() then S.change(c,c,EFFECT_UPDATE_LEVEL,tc:GetLevel()) end
	end)
	c:RegisterEffect(e)
	local d=Effect.CreateEffect(c)
	d:SetDescription(aux.Stringid(c:GetOriginalCode(),2))
	d:SetType(EFFECT_TYPE_IGNITION)
	d:SetCategory(CATEGORY_SPECIAL_SUMMON)
	d:SetRange(LOCATION_MZONE)
	d:SetCountLimit(1,c:GetOriginalCode()+20000000)
	d:SetCost(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return c:IsReleasable() and Duel.IsExistingMatchingCard(lower,tp,LOCATION_MZONE,0,1,c,e,tp,c) end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RELEASE)
		local g=Duel.SelectMatchingCard(tp,lower,tp,LOCATION_MZONE,0,1,1,c,e,tp,c)
		e:SetLabel(c:GetLevel()-g:GetFirst():GetLevel())
		g:AddCard(c)
		Duel.Release(g,REASON_COST)
	end)
	d:SetOperation(function(e,tp)
		S.lock(c,tp)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local sc=Duel.SelectMatchingCard(tp,synchro,tp,LOCATION_EXTRA,0,1,1,nil,e,tp,e:GetLabel(),nil):GetFirst()
		if not sc then return end
		transform(c,tp)
		if Duel.SpecialSummon(sc,SUMMON_TYPE_SYNCHRO,tp,tp,false,false,POS_FACEUP)>0 then sc:CompleteProcedure() end
	end)
	c:RegisterEffect(d)
end
local function tribute(tc,rc)
	return tc:IsLocation(LOCATION_MZONE+LOCATION_HAND) and S.lswarm(tc) and tc:IsCanBeRitualMaterial(rc)
end
local function ritual(tc,e,tp,race)
	if not (tc:IsType(TYPE_RITUAL) and tc:IsRace(race) and tc:IsLevel(4) and S.lswarm(tc)
		and tc:IsCanBeSpecialSummoned(e,SUMMON_TYPE_RITUAL,tp,false,false)) then return false end
	local g=Duel.GetRitualMaterial(tp):Filter(tribute,e:GetHandler(),tc)
	return g:CheckSubGroup(aux.RitualCheck,1,#g,tp,tc,4,"Greater")
end
function S.ritual(c,race)
	local d=Effect.CreateEffect(c)
	d:SetDescription(aux.Stringid(c:GetOriginalCode(),2))
	d:SetType(EFFECT_TYPE_IGNITION)
	d:SetCategory(CATEGORY_SPECIAL_SUMMON)
	d:SetRange(LOCATION_MZONE)
	d:SetCountLimit(1,c:GetOriginalCode()+20000000)
	d:SetCost(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return c:IsReleasable() and Duel.IsExistingMatchingCard(ritual,tp,LOCATION_EXTRA,0,1,nil,e,tp,race) end
		Duel.Release(c,REASON_COST)
	end)
	d:SetOperation(function(e,tp)
		S.lock(c,tp)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local rc=Duel.SelectMatchingCard(tp,ritual,tp,LOCATION_EXTRA,0,1,1,nil,e,tp,race):GetFirst()
		if not rc then return end
		local g=Duel.GetRitualMaterial(tp):Filter(tribute,c,rc)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RELEASE)
		local mat=g:SelectSubGroup(tp,aux.RitualCheck,false,1,#g,tp,rc,4,"Greater")
		if not mat then return end
		transform(c,tp)
		rc:SetMaterial(mat)
		Duel.ReleaseRitualMaterial(mat)
		Duel.BreakEffect()
		if Duel.SpecialSummon(rc,SUMMON_TYPE_RITUAL,tp,tp,false,false,POS_FACEUP)>0 then rc:CompleteProcedure() end
	end)
	c:RegisterEffect(d)
end
function S.pair(e)
	return Duel.IsExistingMatchingCard(function(tc) return tc:IsFaceup() and tc:IsSetCard(SET_CAPTIVELSWARM) end,
		e:GetHandlerPlayer(),LOCATION_MZONE,0,1,e:GetHandler())
end
function S.boss(c)
	c:EnableReviveLimit()
	c:SetUniqueOnField(1,0,c:GetOriginalCode())
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_SINGLE)
	e:SetCode(EFFECT_SPSUMMON_CONDITION)
	e:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e:SetValue(function(_,re,sp,st)
		return not c:IsLocation(LOCATION_EXTRA) or (c:IsType(TYPE_RITUAL) and st&SUMMON_TYPE_RITUAL==SUMMON_TYPE_RITUAL)
			or (c:IsType(TYPE_SYNCHRO) and re and re:IsActivated())
	end)
	c:RegisterEffect(e)
end
local function victim(tc,e,tp,equip)
	if not tc:IsType(TYPE_MONSTER) or not Era.IsFemale(tc) then return false end
	if equip then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0 and not tc:IsForbidden() end
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and tc:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP_DEFENSE)
end
function S.ritualBoss(c,equip)
	S.boss(c)
	local zone=equip and LOCATION_EXTRA or LOCATION_DECK
	local function mill(tc) return tc:IsType(TYPE_MONSTER) and Era.IsFemale(tc) and tc:IsAbleToGrave() end
	S.trigger(c,EVENT_SPSUMMON_SUCCESS,0,function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(mill,tp,0,zone,1,nil) end
	end,function(e,tp)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
		Duel.SendtoGrave(Duel.SelectMatchingCard(tp,mill,tp,0,zone,1,1,nil),REASON_EFFECT)
	end)
	local e=Effect.CreateEffect(c)
	e:SetDescription(aux.Stringid(c:GetOriginalCode(),1))
	e:SetType(EFFECT_TYPE_IGNITION)
	e:SetRange(LOCATION_MZONE)
	e:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e:SetCountLimit(1,c:GetOriginalCode()+10000000)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
		if chkc then return chkc:IsLocation(LOCATION_GRAVE) and victim(chkc,e,tp,equip) end
		if chk==0 then return Duel.IsExistingTarget(victim,tp,LOCATION_GRAVE,LOCATION_GRAVE,1,nil,e,tp,equip) end
		Duel.SelectTarget(tp,victim,tp,LOCATION_GRAVE,LOCATION_GRAVE,1,1,nil,e,tp,equip)
	end)
	e:SetOperation(function(e,tp)
		local tc=Duel.GetFirstTarget()
		if not tc or not tc:IsRelateToEffect(e) or not victim(tc,e,tp,equip) then return end
		if equip then
			if not c:IsFaceup() or not c:IsRelateToEffect(e) or not Duel.Equip(tp,tc,c) then return end
			S.change(tc,c,EFFECT_EQUIP_LIMIT,function(_,target) return target==c end)
			local boost=Effect.CreateEffect(c)
			boost:SetType(EFFECT_TYPE_EQUIP)
			boost:SetCode(EFFECT_UPDATE_ATTACK)
			boost:SetValue(600)
			boost:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(boost)
		else
			if Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP_DEFENSE)==0 then return end
			if c:IsFaceup() and c:IsRelateToEffect(e) then S.change(c,c,EFFECT_UPDATE_ATTACK,math.max(0,tc:GetBaseAttack()//2),true) end
		end
		Era.Trigger(c,"capture",tc)
	end)
	c:RegisterEffect(e)
	local protect=Effect.CreateEffect(c)
	protect:SetType(EFFECT_TYPE_FIELD)
	protect:SetCode(EFFECT_INDESTRUCTABLE_COUNT)
	protect:SetRange(LOCATION_MZONE)
	protect:SetTargetRange(equip and LOCATION_SZONE or LOCATION_MZONE,0)
	protect:SetCondition(S.pair)
	if not equip then protect:SetTarget(function(_,tc) return S.lswarm(tc) end) end
	protect:SetCountLimit(1)
	protect:SetValue(function(_,re,r) return r&(equip and REASON_EFFECT or REASON_EFFECT+REASON_BATTLE)~=0 end)
	c:RegisterEffect(protect)
end
end

-- Illusion Eyes. A marked Equip Card counts only for the monster that absorbed it.
Era.Eyes={}
do
local X=Era.Eyes
X.counter=0x1e43
X.magic=RACE_SPELLCASTER+RACE_UNCONFIRMED
X.reset=RESET_EVENT+RESETS_STANDARD
X.change=Era.Swarm.change
X.add=Era.Swarm.add
X.trigger=Era.Swarm.trigger
-- Player-facing scenes in the source run only for MASTER's activations.
function X.scene(c,trigger,target,count,doer)
	if c:GetControler()==(EraMasterPlayer or 0) then Era.Trigger(c,trigger,target,count,doer) end
end
function X.effect(c,kind,range,code,index,op,tg,con,cost)
	local e=Effect.CreateEffect(c)
	e:SetType(kind)
	if range then e:SetRange(range) end
	if code then e:SetCode(code) end
	if index then
		e:SetDescription(aux.Stringid(c:GetOriginalCode(),index))
		e:SetCountLimit(1,c:GetOriginalCode()+index*10000000)
	end
	if con then e:SetCondition(con) end
	if cost then e:SetCost(cost) end
	if tg then e:SetTarget(tg) end
	if op then e:SetOperation(op) end
	c:RegisterEffect(e)
	return e
end
function X.field(c,code,own,other,tg,value)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_FIELD)
	e:SetCode(code)
	e:SetRange(LOCATION_MZONE)
	e:SetTargetRange(own,other)
	e:SetTarget(tg)
	if value then e:SetValue(value) end
	c:RegisterEffect(e)
end
function X.single(c,code,value)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_SINGLE)
	e:SetCode(code)
	e:SetRange(LOCATION_MZONE)
	e:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e:SetValue(value)
	c:RegisterEffect(e)
end
function X.trap(c)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_SINGLE)
	e:SetCode(EFFECT_TRAP_ACT_IN_HAND)
	e:SetCondition(function(e) return Duel.GetTurnPlayer()~=e:GetHandlerPlayer() end)
	c:RegisterEffect(e)
end
function X.face(tc,code) return tc:IsFaceup() and tc:IsCode(code) end
function X.has(tp,code,loc) return Duel.IsExistingMatchingCard(X.face,tp,loc or LOCATION_MZONE,0,1,nil,code) end
function X.female(tc) return tc:IsType(TYPE_MONSTER) and Era.IsFemale(tc) end
function X.femaleEquip(tc) return X.female(tc) and not tc:IsForbidden() end
function X.active(e)
	local c=e:GetHandler()
	return c:IsRelateToEffect(e) and c:IsFaceup()
end
function X.pick(tp,filter,own,other,hint,...)
	Duel.Hint(HINT_SELECTMSG,tp,hint)
	return Duel.SelectMatchingCard(tp,filter,tp,own,other,1,1,nil,...):GetFirst()
end
function X.search(tp,filter,own,...)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	X.add(Duel.SelectMatchingCard(tp,filter,tp,own,0,1,1,nil,...),tp)
end
function X.attach(tp,tc,host,marked)
	if not tc or not host or not host:IsFaceup() or not host:IsLocation(LOCATION_MZONE)
		or Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 or not Duel.Equip(tp,tc,host) then return false end
	local e=Effect.CreateEffect(host)
	e:SetType(EFFECT_TYPE_SINGLE)
	-- A binding Doll or Rotor disables its host. Its own equip limit must survive that disable.
	e:SetProperty(marked and EFFECT_FLAG_OWNER_RELATE or EFFECT_FLAG_CANNOT_DISABLE)
	e:SetCode(EFFECT_EQUIP_LIMIT)
	e:SetValue(function(_,target) return target==host end)
	e:SetReset(X.reset)
	tc:RegisterEffect(e)
	if marked then tc:RegisterFlagEffect(88005,X.reset,0,1,host:GetFieldID()) end
	return true
end
function X.absorbed(tc,host)
	return tc:GetFlagEffect(88005)>0 and tc:GetFlagEffectLabel(88005)==host:GetFieldID()
end
function X.equips(host) return host:GetEquipGroup():Filter(X.absorbed,nil,host) end
function X.bind(tp,c,tc)
	if not X.attach(tp,c,tc,false) then return false end
	for _,code in ipairs({EFFECT_DISABLE,EFFECT_DISABLE_EFFECT,EFFECT_CANNOT_ATTACK}) do
		local e=Effect.CreateEffect(c)
		e:SetType(EFFECT_TYPE_EQUIP)
		e:SetCode(code)
		e:SetReset(X.reset)
		c:RegisterEffect(e)
	end
	X.scene(c,"bind",tc)
	return true
end
function X.boundEnd(c)
	X.effect(c,EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS,LOCATION_SZONE,EVENT_PHASE+PHASE_END,nil,function()
		local tc=c:GetEquipTarget()
		if tc then X.scene(c,"end",tc) end
	end,nil,function() return c:GetEquipTarget()~=nil end):SetCountLimit(1)
end
function X.battle(c,bind)
	X.effect(c,EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F,LOCATION_MZONE,EVENT_ATTACK_ANNOUNCE,nil,function(e,tp)
		local tc=c:GetBattleTarget()
		if not tc or not Duel.NegateAttack() or not X.active(e) then return end
		if bind then X.bind(tp,c,tc) else X.scene(c,"battle",tc) end
	end,nil,function()
		local tc=c:GetBattleTarget()
		return tc and tc:IsFaceup() and Era.IsFemale(tc)
	end)
end
function X.returnCost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():IsAbleToDeckAsCost() end
	Duel.SendtoDeck(e:GetHandler(),nil,SEQ_DECKSHUFFLE,REASON_COST)
end
function X.replace(c,filter,op)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e:SetCode(EFFECT_DESTROY_REPLACE)
	e:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e:SetRange(LOCATION_MZONE)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return not c:IsReason(REASON_REPLACE) and c:IsReason(REASON_BATTLE+REASON_EFFECT)
			and Duel.IsExistingMatchingCard(filter,tp,LOCATION_ONFIELD,0,1,nil,c,eg) end
		if not Duel.SelectYesNo(tp,aux.Stringid(c:GetOriginalCode(),3)) then return false end
		local tc=X.pick(tp,filter,LOCATION_ONFIELD,0,HINTMSG_REMOVE,c,eg)
		e:SetLabelObject(tc)
		return tc~=nil
	end)
	e:SetOperation(function(e,tp)
		local tc=e:GetLabelObject()
		if Duel.Remove(tc,POS_FACEUP,REASON_EFFECT+REASON_REPLACE)>0 then op(c,tp,tc) end
	end)
	c:RegisterEffect(e)
end
function X.suppress(c,filter)
	for _,code in ipairs({EFFECT_DISABLE,EFFECT_DISABLE_EFFECT,EFFECT_CANNOT_ATTACK}) do
		X.field(c,code,LOCATION_MZONE,LOCATION_MZONE,filter)
	end
end
end

-- Shared effect construction for Holstein and Kaikanju. Keep all state duel-local.
do
local M,H,S,G,D,X,F=LOCATION_MZONE,LOCATION_HAND,LOCATION_SZONE,LOCATION_GRAVE,LOCATION_DECK,LOCATION_EXTRA,LOCATION_FZONE
local A=LOCATION_ONFIELD
local std=RESET_EVENT+RESETS_STANDARD
local turn=std+RESET_PHASE+PHASE_END
local function main() return Duel.IsMainPhase() end
local function battle() return Duel.GetCurrentPhase()>=PHASE_BATTLE_START and Duel.GetCurrentPhase()<=PHASE_BATTLE end
local function has(p,l,r,f,ex) return Duel.IsExistingMatchingCard(f,p,l,r,1,ex) end
local function pick(p,l,r,f,ex,hint)
	Duel.Hint(HINT_SELECTMSG,p,hint or HINTMSG_CONFIRM)
	return Duel.SelectMatchingCard(p,f,p,l,r,1,1,ex):GetFirst()
end
local function add(p,f,l)
	local t=pick(p,l or D,0,function(c) return f(c) and c:IsAbleToHand() end,nil,HINTMSG_ATOHAND)
	if t and Duel.SendtoHand(t,nil,REASON_EFFECT)>0 then Duel.ConfirmCards(1-p,t) return true end
end
local function eff(c,typ,loc,ev,n,check,op,cost)
	local e=Effect.CreateEffect(c)
	e:SetType(typ)
	if loc then e:SetRange(loc) end
	if ev then e:SetCode(ev) end
	if n then e:SetCountLimit(1,c:GetOriginalCode()+n*1000000) end
	if cost then e:SetCost(cost) end
	if check then e:SetTarget(function(e,p,g,ep,v,re,r,rp,chk)
		if chk==0 then return check(e,p,g,ep,v,re,r,rp) end
	end) end
	if op then e:SetOperation(op) end
	c:RegisterEffect(e)
	return e
end
local function single(c,k,v,reset,cond)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_SINGLE)
	e:SetCode(k)
	e:SetValue(v or 1)
	if cond then e:SetCondition(cond) end
	if reset then e:SetReset(reset) end
	c:RegisterEffect(e,true)
	return e
end
local function negate(t,reset)
	single(t,EFFECT_DISABLE,1,reset or turn)
	single(t,EFFECT_DISABLE_EFFECT,1,reset or turn)
end
local function room(p) return Duel.GetLocationCount(p,M)>0 end
local function summon(e,p,f,l,pos,ignore)
	if not room(p) then return end
	local t=pick(p,l,0,function(c) return f(c) and c:IsCanBeSpecialSummoned(e,0,p,ignore or false,ignore or false,pos or POS_FACEUP) end,nil,HINTMSG_SPSUMMON)
	if t and Duel.SpecialSummon(t,0,p,p,ignore or false,ignore or false,pos or POS_FACEUP)>0 then return t end
end
local function remove(e,p,g,ep,v,re,r,rp,chk)
	if chk==0 then return e:GetHandler():IsAbleToRemoveAsCost() end
	Duel.Remove(e:GetHandler(),POS_FACEUP,REASON_COST)
end
local function female(c) return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and (not c:IsOnField() or c:IsFaceup()) end
local function target(e,l,r,f)
	e:SetProperty(EFFECT_FLAG_CARD_TARGET)
	local prev=e:GetTarget()
	e:SetTarget(function(e,p,g,ep,v,re,reason,rp,chk,chkc)
		local function valid(t) return f(t,e,p) end
		if chkc then return chkc:IsLocation(chkc:IsControler(p) and l or r) and valid(chkc) end
		if chk==0 then return (not prev or prev(e,p,g,ep,v,re,reason,rp,0)) and Duel.IsExistingTarget(valid,p,l,r,1,nil) end
		Duel.Hint(HINT_SELECTMSG,p,HINTMSG_TARGET)
		Duel.SelectTarget(p,valid,p,l,r,1,1,nil)
	end)
end
local function related(e)
	local t=Duel.GetFirstTarget()
	if t and t:IsRelateToEffect(e) then return t end
end
local I,Q,T,U,C=EFFECT_TYPE_IGNITION,EFFECT_TYPE_QUICK_O,EFFECT_TYPE_ACTIVATE,EFFECT_TYPE_TRIGGER_O,EFFECT_TYPE_CONTINUOUS
local field,one=EFFECT_TYPE_FIELD,EFFECT_TYPE_SINGLE
local free=EVENT_FREE_CHAIN
local function cow(c) return c:IsType(TYPE_MONSTER) and c:IsOriginalSetCard(SET_HOLSTEIN) end
local function farm(p) return Duel.IsExistingMatchingCard(function(t) return t:IsFaceup() and t:IsCode(79555) and not t:IsDisabled() end,p,F,0,1,nil) end
local function normal(c) return c:IsSetCard(SET_HOLSTEIN) and c:IsType(TYPE_SPELL) and not c:IsType(TYPE_FIELD+TYPE_CONTINUOUS+TYPE_QUICKPLAY+TYPE_EQUIP+TYPE_RITUAL) end
local function trap(c) return c:IsSetCard(SET_HOLSTEIN) and c:IsType(TYPE_TRAP) end
local function milk(c) Era.Trigger(c,"milk",c) end
local sizes,drip={},{}
local function size(c) return sizes[c] or 0 end
local function setSize(c,value)
	sizes[c]=value
	-- Only the small form uses 79557 art. Growth restores the common artwork.
	c:ResetFlagEffect(ERA_FLAG_ART_HOST)
	if c:GetOriginalCode()==179557 and value>=0 then
		c:RegisterFlagEffect(ERA_FLAG_ART_HOST,0,EFFECT_FLAG_CANNOT_DISABLE,1,79556)
	end
end
local function heat(c,source,freeAttack)
	Era.SetAroused(c,source,nil,freeAttack or cow(c))
	if freeAttack then c:RegisterFlagEffect(99554,std,0,1) end
end
local function maximum(c)
	c:EnableReviveLimit()
	aux.AddLinkProcedure(c,cow,3,3)
	local function pair(t,p,e)
		return cow(t) and t:IsCanBeSpecialSummoned(e,0,p,false,false,POS_FACEUP_DEFENSE)
	end
	local e=eff(c,one+EFFECT_TYPE_TRIGGER_F,nil,EVENT_SPSUMMON_SUCCESS,1,nil,function(e,p)
		if not c:IsRelateToEffect(e) then return end
		local g=Duel.GetMatchingGroup(pair,p,G,0,nil,p,e)
		if g:GetClassCount(Card.GetCode)<2 then return end
		local t=g:Select(p,1,1,nil):GetFirst()
		local u=g:Filter(function(x) return not x:IsCode(t:GetCode()) end,nil):Select(p,1,1,nil):GetFirst()
		local rest=Duel.GetMatchingGroup(aux.TRUE,p,M,0,c)
		if #rest>0 then Duel.SendtoGrave(rest,REASON_EFFECT) end
		if Duel.GetLocationCount(p,M)<2 then return end
		if Duel.SpecialSummon(Group.FromCards(t,u),0,p,p,false,false,POS_FACEUP_DEFENSE)==2 then
			c:RegisterFlagEffect(179559,std,0,1)
		end
	end)
	e:SetCondition(function() return c:IsSummonType(SUMMON_TYPE_LINK) end)
	e:SetTarget(function(_,_,_,_,_,_,_,_,chk) if chk==0 then return true end Duel.SetChainLimit(function(_,rp,tp) return rp==tp end) end)
	local function active() return c:GetFlagEffect(179559)>0 end
	single(c,EFFECT_EXTRA_ATTACK,function() return Duel.GetMatchingGroupCount(Card.IsDefensePos,c:GetControler(),M,M,nil) end,nil,function() return active() and Era.IsAroused(c) end)
	for _,code in ipairs({EFFECT_CANNOT_CHANGE_POSITION,EFFECT_CANNOT_ATTACK}) do
		local lock=Effect.CreateEffect(c)
		lock:SetType(field)
		lock:SetCode(code)
		lock:SetRange(M)
		lock:SetTargetRange(M,M)
		lock:SetCondition(active)
		lock:SetTarget(function(_,t) return t:IsDefensePos() end)
		c:RegisterEffect(lock)
	end
end
local function form(c,id)
	local function live() return farm(c:GetControler()) end
	local function onfield() return c:IsFaceup() and c:IsLocation(M) and live() end
	single(c,EFFECT_CHANGE_ATTRIBUTE,({ATTRIBUTE_DARK,ATTRIBUTE_EARTH,ATTRIBUTE_WIND,ATTRIBUTE_WATER})[id-179555],nil,onfield)
	if id==179559 then maximum(c)
	else
		eff(c,I,G,nil,1,function(e,p) return live() and room(p) and c:IsCanBeSpecialSummoned(e,0,p,false,false) end,
			function(e,p) if c:IsRelateToEffect(e) then Duel.SpecialSummon(c,0,p,p,false,false,POS_FACEUP) end end)
		if id==179557 then
			single(c,EFFECT_DEFENSE_ATTACK,1,nil,onfield)
			single(c,EFFECT_PIERCE,1,nil,onfield)
		elseif id==179558 then
			eff(c,one+U,nil,EVENT_DESTROYED,nil,function(e,p) return live() and room(p) and has(p,G,0,cow) end,
				function(e,p) summon(e,p,cow,G) end):SetCountLimit(1)
		end
		eff(c,Q,M,free,nil,function() return live() and battle() end,function()
			if onfield() then milk(c) heat(c,c) end
		end):SetCountLimit(1)
	end
	local e=eff(c,one+U,nil,EVENT_ATTACK_ANNOUNCE,nil,nil,function(e,p)
		local t=Duel.GetAttackTarget()
		if not t or not c:IsRelateToEffect(e) or not Duel.NegateAttack() then return end
		Era.Trigger(c,"interrupt",c)
		if id==179556 then
			single(t,EFFECT_SET_ATTACK_FINAL,t:GetAttack()//2,std)
			single(t,EFFECT_SET_DEFENSE_FINAL,t:GetDefense()//2,std)
		elseif id==179557 then
			Duel.ChangePosition(t,POS_FACEUP_DEFENSE)
			if size(c)<0 then negate(t,std) end
		elseif id==179558 then
			Duel.GetControl(t,p,PHASE_END,1)
			Duel.ChangePosition(c,POS_FACEUP_DEFENSE)
		else
			Duel.ChangePosition(t,POS_FACEUP_DEFENSE)
			single(t,EFFECT_IGNORE_BATTLE_TARGET,1,std)
			return
		end
		c:ResetFlagEffect(ERA_FLAG_AROUSED)
		if id~=179558 then single(c,EFFECT_EXTRA_ATTACK,1,turn) end
	end)
	e:SetCondition(function() return (id==179559 or live()) and Era.IsAroused(c) and c:GetFlagEffect(99554)==0 and Duel.GetAttackTarget()~=nil end)
end
local function rewrite(p,src,id,all)
	local code,owner,gender=Era.CopyIdentity(src)
	local list={}
	if all then
		for t in aux.Next(Duel.GetMatchingGroup(Card.IsCode,p,D+H+M+S+G+(id==179559 and X or 0),0,nil,src:GetCode())) do
			if t~=src then list[#list+1]=t end
		end
		list[#list+1]=Duel.CreateToken(p,id)
	end
	list[#list+1]=src
	for _,t in ipairs(list) do
		t:RegisterHolstein(id,p,src)
		-- The original keeps its own temporary modifiers and their normal expiry.
		local snapshot=gender
		if t==src then snapshot=t:GetFlagEffectLabel(ERA_FLAG_COPIED_GENDER) end
		Era.SetStoredCharacter(t,t,code,owner,snapshot)
		single(t,EFFECT_ADD_SETCODE,SET_HOLSTEIN,0)
		setSize(t,({1,-1,2,2})[id-179555])
		form(t,id)
		if id==179559 and not t:IsLocation(X) then Duel.SendtoDeck(t,p,SEQ_DECKTOP,REASON_EFFECT)
		elseif not t:IsLocation(A+D+H+G+X) then Duel.SendtoHand(t,p,REASON_EFFECT) end
	end
end
local function grant(c)
	if drip[c] then return end
	drip[c]=true
	eff(c,field+EFFECT_TYPE_TRIGGER_F,M,EVENT_PHASE+PHASE_STANDBY,nil,nil,function()
		milk(c)
		single(c,EFFECT_UPDATE_ATTACK,250,std)
		single(c,EFFECT_UPDATE_DEFENSE,250,std)
	end):SetCountLimit(1)
	eff(c,field+C,M,EVENT_CHAINING,nil,nil,function(e,p,g,ep,v,re)
		if c:IsDefensePos() and not re:GetHandler():IsSetCard(SET_HOLSTEIN) then milk(c) Duel.Recover(p,100,REASON_EFFECT) end
	end)
end
function Era.Holstein(c,id)
	if id>=179556 then return end -- initialized per converted instance by rewrite
	if id==79555 then
		eff(c,T,nil,free,nil,nil,nil)
		eff(c,I,F,nil,nil,nil,function(e,p)
			if not c:IsRelateToEffect(e) then return end
			if e:GetLabel()==1 then
				local t=pick(p,D,0,cow)
				if t and Duel.SendtoGrave(t,REASON_EFFECT)>0 then Duel.Recover(p,1000,REASON_EFFECT) end
			else add(p,e:GetLabel()==2 and normal or trap) end
		end,function(e,p,g,ep,v,re,r,rp,chk)
			local function ok(t)
				return t:IsDiscardable() and has(p,D,0,t:IsType(TYPE_MONSTER) and cow or t:IsType(TYPE_SPELL) and normal or trap)
			end
			if chk==0 then return has(p,H,0,ok) end
			local t=pick(p,H,0,ok)
			e:SetLabel(t:IsType(TYPE_MONSTER) and 1 or t:IsType(TYPE_SPELL) and 2 or 3)
			Duel.SendtoGrave(t,REASON_COST+REASON_DISCARD)
		end)
	elseif id<80000 then
		local zones=D+H+M+(id==79559 and X or 0)
		local function ok(t) return female(t) and not cow(t) and (not t:IsType(TYPE_TOKEN) or Era.IsEraMonsterToken(t)) end
		eff(c,T,nil,free,1,function(e,p) return has(p,zones,0,ok) end,function(e,p)
			local src=pick(p,zones,0,ok)
			if not src then return end
			rewrite(p,src,id+100000,true)
			local function search(t) return (id==79556 and t:IsCode(79555)) or (id==79557 and normal(t)) or (id==79558 and trap(t)) or (id==79559 and t:IsSetCard(SET_HOLSTEIN)) end
			local function ss(t) return cow(t) and (id==79559 or t:GetOriginalCode()==id+100000) and t:IsCanBeSpecialSummoned(e,0,p,false,false) end
			local loc=id==79559 and D+G or H
			if room(p) and has(p,loc,0,ss) and (not has(p,D,0,search) or Duel.SelectYesNo(p,aux.Stringid(id,0))) then summon(e,p,ss,loc)
			else add(p,search) end
		end)
	else
		single(c,EFFECT_TRAP_ACT_IN_HAND,1,nil,function() return not has(c:GetControler(),S,0,Card.IsFacedown) end)
		local function allowed(e,p) return battle() or (main() and (id~=99556 or Duel.GetTurnPlayer()==p)) end
		local function noncow(t) return t:IsFaceup() and not t:IsSetCard(SET_HOLSTEIN) and t:IsAbleToGrave() end
		local function usable(e,p)
			if not allowed(e,p) then return false end
			if id==99553 then return has(p,A,0,Card.IsAbleToHand,c) and has(p,D,0,function(t) return t:IsSetCard(SET_HOLSTEIN) end) end
			if id==99554 then return room(p) and has(p,H+G,0,function(t) return cow(t) and t:IsCanBeSpecialSummoned(e,0,p,false,false) end) end
			if id==99555 then return has(p,M,M,female) end
			return has(p,A,A,noncow,c)
		end
		local function pressure(e,p,g,ep,v,re,r,rp,chk)
			local function spell(t) return normal(t) and t:IsAbleToGraveAsCost() end
			local function animal(t) return cow(t) and t:IsFaceup() and t:IsAbleToGraveAsCost() end
			if chk==0 then return has(p,D+H,0,spell) and has(p,M,0,animal) end
			local t=pick(p,D+H,0,spell)
			local senior=pick(p,M,0,animal)
			e:SetLabel(t:GetOriginalCode()+100000)
			e:SetLabelObject(senior)
			Duel.SendtoGrave(Group.FromCards(t,senior),REASON_COST)
		end
		eff(c,T,nil,free,id<99555 and 1 or nil,usable,function(e,p)
			if id==99553 then
				local t=pick(p,A,0,Card.IsAbleToHand,c)
				if t and Duel.SendtoHand(t,nil,REASON_EFFECT)>0 then add(p,function(x) return x:IsSetCard(SET_HOLSTEIN) end) end
			elseif id==99554 then
				local t=summon(e,p,cow,H+G)
				if t then heat(t,c,true) grant(t) Era.Trigger(c,"drip",t) end
			elseif id==99555 then
				local t=pick(p,M,M,female)
				if not t then return end
				local big
				for u in aux.Next(Duel.GetMatchingGroup(cow,p,M,0,nil)) do if u:IsFaceup() and (not big or size(u)>size(big)) then big=u end end
				if big then
					heat(big,c)
					if Duel.SelectYesNo(p,aux.Stringid(id,0)) then setSize(big,size(big)+1) end
				end
				setSize(t,big and size(big) or size(t)+1)
				heat(t,c)
				Era.Trigger(c,"size",t,size(t))
			else
				local t=pick(p,A,A,noncow,c)
				if not t then return end
				if female(t) then
					if t:IsControler(p) or Duel.GetControl(t,p)>0 then
						rewrite(p,t,e:GetLabel(),false)
						Era.Trigger(c,"impression",t,0,e:GetLabelObject())
					end
				else Duel.SendtoGrave(t,REASON_EFFECT) end
			end
		end,id==99556 and pressure or nil)
		local function gy(e,p)
			if id==99553 then return battle() and has(p,D+H,0,function(t) return t:IsCode(79555) end) end
			if id==99554 then return battle() and has(p,M,0,female) end
			if id==99555 then return c:IsAbleToHand() and has(p,M+G,0,function(t) return t:IsRace(RACE_BEAST) and t:IsType(TYPE_NORMAL) end) end
			return has(p,G,0,function(t) return t:IsSetCard(SET_HOLSTEIN) and t:IsAbleToHand() end,c)
		end
		eff(c,id<=99554 and Q or I,G,id<=99554 and free or nil,2,gy,function(e,p)
			if id==99553 then
				local t=pick(p,D+H,0,function(t) return t:IsCode(79555) end)
				if not t then return end
				local old=Duel.GetFieldCard(p,F,0)
				if old then Duel.SendtoGrave(old,REASON_RULE) end
				Duel.MoveToField(t,p,p,F,POS_FACEUP,true)
			elseif id==99554 then local t=pick(p,M,0,female) if t then heat(t,c,true) end
			elseif id==99555 then if c:IsRelateToEffect(e) then Duel.SendtoHand(c,nil,REASON_EFFECT) end
			else add(p,function(t) return t:IsSetCard(SET_HOLSTEIN) end,G) end
		end,id~=99555 and remove or nil)
	end
end
-- Kaikanju
local mark=0x1e47
local function beast(t) return t:IsSetCard(SET_KAIKANJU) end
local function maiden(t) return t:IsOriginalSetCard(SET_KAIKAN_MAIDEN) end
local function male(t) return beast(t) and Era.IsMale(t) and t:GetLevel()>=7 and (not t:IsOnField() or t:IsFaceup()) end
local function plant(t) return t:IsFaceup() and t:GetFlagEffect(199615)>0 end
local function seed(src,t,p,doer)
	if not t or not t:IsLocation(G+M) or Duel.GetLocationCount(1-p,S)<1 then return end
	if not Duel.MoveToField(t,p,1-p,S,POS_FACEUP,true) then return end
	single(t,EFFECT_CHANGE_TYPE,TYPE_SPELL+TYPE_CONTINUOUS,std)
	t:RegisterFlagEffect(199615,std,0,1)
	t:EnableCounterPermit(mark,S)
	if doer and src:GetOriginalCode()~=59771 then Era.Trigger(src,"capture",t,doer:GetOriginalCode(),doer) end
	return true
end
local function train(src,t,actor,continued)
	if not plant(t) then return end
	local n=(maiden(t) or t:IsOriginalSetCard(SET_KAIKANJU)) and 2 or 1
	if not continued and t:IsOriginalSetCard(SET_KAIKANJU) then Era.Trigger(src,"reward",t,0,actor) end
	Era.Trigger(src,"train",t,actor:GetOriginalCode(),actor)
	t:AddCounter(mark,n)
end
local function pay(n)
	return function(e,p,g,ep,v,re,r,rp,chk)
		if chk==0 then return Duel.IsCanRemoveCounter(p,1,1,mark,n,REASON_COST) end
		Duel.RemoveCounter(p,1,1,mark,n,REASON_COST)
	end
end
local function model(c,t)
	local code,owner=Era.OriginCode(t),Era.OriginOwner(t)
	local keep=std-RESET_TOFIELD
	Era.SetStoredCharacter(c,c,code,owner)
	single(c,EFFECT_ADD_SETCODE,SET_KAIKAN_MAIDEN,keep)
	Era.SetGender(c,c,ERA_GENDER_FEMALE,keep)
	if c:GetOriginalCode()==59770 then
		single(c,EFFECT_SET_BASE_ATTACK,math.max(2000,t:GetTextAttack()+500),keep)
		single(c,EFFECT_SET_BASE_DEFENSE,math.max(2000,t:GetTextDefense()+500),keep)
	else single(c,EFFECT_ADD_SETCODE,SET_KAIKANJU,keep) end
end
local function boss(c,id)
	local synch=id==59770
	c:EnableReviveLimit()
	local kind=synch and SUMMON_TYPE_SYNCHRO or SUMMON_TYPE_XYZ
	local proc=Effect.CreateEffect(c)
	proc:SetType(field)
	proc:SetCode(EFFECT_SPSUMMON_PROC)
	proc:SetRange(X)
	proc:SetValue(kind)
	proc:SetProperty(EFFECT_FLAG_UNCOPYABLE+EFFECT_FLAG_SPSUM_PARAM)
	proc:SetTargetRange(synch and POS_FACEUP_ATTACK or POS_FACEUP,synch and 1 or 0)
	if not synch then proc:SetCountLimit(1,id) end
	local function mat(t) return t:IsCode(39890) and t:IsReleasable(REASON_SPSUMMON) end
	local function use(t)
		if synch then return female(t) and t:IsReleasable(REASON_SPSUMMON) and Duel.GetMZoneCount(t:GetControler(),t)>0 end
		return plant(t) and maiden(t) and t:GetCounter(mark)>=3 and t:IsAbleToGraveAsCost()
	end
	proc:SetCondition(function(e,t)
		if not t then return true end
		local p=t:GetControler()
		return (synch and has(p,H+M,0,mat) or not synch and Duel.GetLocationCountFromEx(p,p,nil,t)>0) and has(p,0,synch and M or S,use)
	end)
	proc:SetOperation(function(e,p)
		local t=pick(p,0,synch and M or S,use)
		if not t then return end
		model(c,t)
		if synch then
			local g=Group.FromCards(t,pick(p,H+M,0,mat))
			c:SetMaterial(g)
			Duel.Release(g,REASON_SPSUMMON+REASON_MATERIAL+REASON_SYNCHRO)
		else Duel.SendtoGrave(t,REASON_COST) end
	end)
	c:RegisterEffect(proc)
	single(c,EFFECT_SPSUMMON_CONDITION,function(e,re,sp,st) return re==proc end):SetProperty(EFFECT_FLAG_UNCOPYABLE+EFFECT_FLAG_CANNOT_DISABLE)
	eff(c,one+C,nil,EVENT_SPSUMMON_SUCCESS,nil,nil,function()
		Era.Trigger(c,c:GetFlagEffect(79745)>0 and "rebirth" or "transform",c)
	end)
	if synch then
		local b=eff(c,one+C,nil,EVENT_BATTLE_START,nil,nil,function()
			if Era.IsEraCard(c:GetBattleTarget()) then single(c,EFFECT_UPDATE_ATTACK,1000,std+RESET_PHASE+PHASE_DAMAGE) end
			Era.Trigger(c,"battle",c)
		end)
		eff(c,I,M,nil,nil,function(e,p) return has(p,0,A,Era.IsEraCard) end,function(e,p)
			local t=pick(p,0,A,Era.IsEraCard)
			if t then Duel.SendtoGrave(t,REASON_RULE) end
		end,pay(5))
	else
		c:EnableCounterPermit(mark)
		for _,k in ipairs({EFFECT_UPDATE_ATTACK,EFFECT_UPDATE_DEFENSE}) do
			local b=single(c,k,function() return c:GetCounter(mark)*250 end)
			b:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
			b:SetRange(M)
		end
		local function protected() return has(c:GetControler(),M,0,male) end
		for _,k in ipairs({EFFECT_INDESTRUCTABLE,EFFECT_CANNOT_BE_EFFECT_TARGET}) do
			local b=single(c,k,1,nil,protected)
			b:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
			b:SetRange(M)
		end
		eff(c,one+C,nil,EVENT_BATTLE_START,nil,nil,function() Era.Trigger(c,"battle",c) end)
		eff(c,I,M,nil,2,function(e,p) return c:GetAttackAnnouncedCount()==0 and room(p) and has(p,G,0,male) end,function(e,p)
			local t=summon(e,p,male,G)
			if t then
				negate(t)
				if c:IsRelateToEffect(e) then
					Era.Trigger(c,"welcome",c,0,t)
					Era.Trigger(c,"train",c,t:GetOriginalCode(),t)
					c:AddCounter(mark,2)
				end
			end
		end,function(e,p,...)
			local chk=select(7,...)
			local ok=pay(2)(e,p,...)
			if chk==0 then return ok end
			single(c,EFFECT_CANNOT_ATTACK,1,turn)
		end)
	end
	local interrupt=eff(c,Q,M,EVENT_CHAINING,3,nil,function(e,p,g,ep,v,re)
		if not Duel.NegateEffect(v) then return end
		if synch then
			if re:GetHandler():IsRelateToEffect(re) then Duel.Destroy(re:GetHandler(),REASON_EFFECT) end
			if c:IsRelateToEffect(e) then single(c,EFFECT_UPDATE_ATTACK,1000,std) end
		else
			Era.Trigger(c,"intercept",c)
			local t=pick(p,0,M,aux.TRUE)
			local gender=t and Era.Gender(t)
			if t and Duel.Destroy(t,REASON_EFFECT)>0 then
				if gender==ERA_GENDER_MALE then Era.Trigger(c,"mount",t,0,c)
				elseif gender~=ERA_GENDER_NONE then Era.Trigger(c,"conquer",t,maiden(t) and 1 or 0,c) end
				if Era.Gender(t)~=ERA_GENDER_NONE and c:IsRelateToEffect(e) then c:AddCounter(mark,2) end
				if maiden(t) then seed(c,t,p,c) end
			end
		end
	end,pay(5))
	interrupt:SetCondition(function(e,p,g,ep,v,re,r,rp)
		return rp~=p and Duel.IsChainDisablable(v) and ((synch and Era.IsEraCard(re:GetHandler()) and not re:GetHandler():IsCode(39890)) or (not synch and re:IsActiveType(TYPE_MONSTER)))
	end)
end
local function helper(t) return t:IsCode(39890) end
local function resource(t) return beast(t) and t:IsType(TYPE_SPELL+TYPE_TRAP) and t:IsAbleToHand() end
local function discard(t) return beast(t) and t:IsDiscardable() end
local function except(t) return not (t:IsFaceup() and maiden(t)) end
local function attacker(c,id)
	eff(c,Q,H,free,1,function(e,p)
		return room(p) and has(p,0,M,female) and c:IsCanBeSpecialSummoned(e,0,p,false,false)
	end,function(e,p)
		if c:IsRelateToEffect(e) then Duel.SpecialSummon(c,0,p,p,false,false,POS_FACEUP) end
		local lock=Effect.CreateEffect(c)
		lock:SetType(field)
		lock:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
		lock:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
		lock:SetTargetRange(1,0)
		lock:SetTarget(function(_,t) return t:IsLocation(H) end)
		lock:SetReset(RESET_PHASE+PHASE_END)
		Duel.RegisterEffect(lock,p)
	end,function(e,p,g,ep,v,re,r,rp,chk)
		local waived=has(p,0,M,function(t) return t:IsFaceup() and maiden(t) end)
		if chk==0 then return waived or has(p,H,0,discard,c) end
		if not waived then Duel.DiscardHand(p,discard,1,1,REASON_COST+REASON_DISCARD,c) end
	end)
	local function awaken() c:RegisterFlagEffect(39891,turn,0,1) end
	if id==39891 or id==39894 then
		eff(c,one+C,nil,EVENT_BATTLE_START,nil,nil,function(e,p)
			local t=c:GetBattleTarget()
			if not t or not female(t) then return end
			if id==39894 then
				if c:GetFlagEffect(39891)>0 and Duel.Destroy(t,REASON_EFFECT)>0 then seed(c,t,p,c) end
			elseif c:GetFlagEffect(39891)==0 then
				awaken()
				single(c,EFFECT_UPDATE_ATTACK,1500,turn)
				single(c,EFFECT_NO_BATTLE_DAMAGE,1,turn)
			end
		end)
	end
	if id~=39891 then
		local awake=eff(c,I,M,nil,2,nil,function(e,p)
			if not c:IsRelateToEffect(e) then return end
			if id==39894 then single(c,EFFECT_SET_ATTACK_FINAL,0,std)
			else
				local t=related(e)
				if not t then return end
				if id==39892 then negate(t)
				else Duel.ChangePosition(t,POS_FACEUP_DEFENSE) single(t,EFFECT_SET_DEFENSE_FINAL,0,std) end
				Era.Trigger(c,"awaken",t,0,c)
			end
			awaken()
		end)
		if id~=39894 then target(awake,0,M,female) end
	end
	if id~=39894 then
		eff(c,one+C,nil,EVENT_BATTLE_DESTROYING,nil,nil,function(e,p)
			local t=c:GetBattleTarget()
			if c:GetFlagEffect(39891)>0 and t and female(t) then seed(c,t,p,c) end
		end)
	end
	local react=eff(c,id==39891 and Q or field+U,M,id==39891 and free or EVENT_SPSUMMON_SUCCESS,3,id==39891 and main or nil,function(e,p)
		local t=related(e)
		if not t then return end
		if id==39891 then
			if Duel.Destroy(t,REASON_EFFECT)>0 and c:IsRelateToEffect(e) then single(c,EFFECT_UPDATE_ATTACK,500,std) end
		elseif id==39892 then negate(t) single(t,EFFECT_SET_ATTACK_FINAL,t:GetAttack()//2,std)
		elseif id==39893 then Duel.SendtoHand(t,nil,REASON_EFFECT)
		elseif c:IsRelateToEffect(e) and Duel.Remove(c,POS_FACEUP,REASON_EFFECT+REASON_TEMPORARY)>0 then
			local back=Effect.CreateEffect(c)
			back:SetType(field+C)
			back:SetCode(EVENT_PHASE+PHASE_END)
			back:SetCountLimit(1)
			back:SetReset(RESET_PHASE+PHASE_END)
			back:SetOperation(function() Duel.ReturnToField(c) end)
			Duel.RegisterEffect(back,p)
			Duel.GetControl(t,p,PHASE_END,1)
		end
	end,pay(2))
	target(react,0,(id==39891 or id==39893) and A or M,function(t)
		return except(t) and (id~=39893 or t:IsAbleToHand()) and (id~=39892 or t:IsFaceup())
	end)
end
local function dual(e,left,right,l,r)
	e:SetProperty(EFFECT_FLAG_CARD_TARGET)
	local prev=e:GetTarget()
	e:SetTarget(function(e,p,g,ep,v,re,rs,rp,chk,chkc)
		if chkc then return false end
		local function eligible(t) return left(t) and Duel.IsExistingTarget(function(u) return right(u,t) end,p,r[1],r[2],1,t) end
		if chk==0 then return (not prev or prev(e,p,g,ep,v,re,rs,rp,0)) and Duel.IsExistingTarget(eligible,p,l,0,1,nil) end
		local a=Duel.SelectTarget(p,eligible,p,l,0,1,1,nil):GetFirst()
		e:SetLabelObject(a)
		Duel.SelectTarget(p,function(t) return right(t,a) end,p,r[1],r[2],1,1,a)
	end)
end
local function pair(e)
	local a=e:GetLabelObject()
	local g=Duel.GetChainInfo(0,CHAININFO_TARGET_CARDS)
	if not a or not g or not a:IsRelateToEffect(e) then return end
	local b=g:Filter(aux.TRUE,a):GetFirst()
	if b and b:IsRelateToEffect(e) then return a,b end
end
local function discardOne(e,p,g,ep,v,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsDiscardable,p,H,0,1,e:GetHandler()) end
	Duel.DiscardHand(p,Card.IsDiscardable,1,1,REASON_COST+REASON_DISCARD,e:GetHandler())
end
local function place(e,p,t,queen)
	local q=queen and p or 1-p
	local b=pick(p,queen and G or X,0,function(x) return x:IsCode(queen and 59771 or 59770) and x:IsCanBeSpecialSummoned(e,0,p,true,true,POS_FACEUP_ATTACK,q) end)
	if b and room(q) and Duel.SpecialSummonStep(b,0,p,q,true,true,POS_FACEUP_ATTACK) then
		model(b,t)
		if queen then b:RegisterFlagEffect(79745,std,0,1) end
		Duel.SpecialSummonComplete()
		return b
	end
end
local function facility(c,id)
	local continuous=id==79741
	c:EnableCounterPermit(mark,S+F)
	if continuous then c:SetCounterLimit(mark,5) end
	eff(c,T,nil,free,1,nil,function(e,p)
		if c:IsRelateToEffect(e) and Duel.SelectYesNo(p,aux.Stringid(id,0)) then
			add(p,function(t) return continuous and t:IsCode(79742) or not continuous and beast(t) and not t:IsCode(id) end)
		end
	end)
	if continuous then
		eff(c,field+C,S,EVENT_SPSUMMON_SUCCESS,nil,nil,function(e,p,g)
			local n=g:FilterCount(female,nil)
			if n>0 then c:AddCounter(mark,math.min(n,5-c:GetCounter(mark))) end
		end)
		local e=eff(c,Q,S,EVENT_CHAINING,3,nil,function(e,p,g,ep,v,re)
			if Duel.NegateEffect(v) and re:GetHandler():IsRelateToEffect(re) then Duel.Destroy(re:GetHandler(),REASON_EFFECT) end
		end,function(e,p,g,ep,v,re,r,rp,chk)
			if chk==0 then return c:IsCanRemoveCounter(p,mark,3,REASON_COST) end
			c:RemoveCounter(p,mark,3,REASON_COST)
		end)
		e:SetCondition(function(e,p,g,ep,v,re,r,rp)
			return rp~=p and re:IsActiveType(TYPE_SPELL+TYPE_TRAP) and Duel.IsChainDisablable(v)
				and has(p,A,A,function(t) return t:IsFaceup() and (female(t) or plant(t)) end) and has(p,M,0,function(t) return beast(t) and t:IsFaceup() end)
		end)
	else
		local e=eff(c,I,F,nil,2,function(e,p) return has(p,M,0,male) end,function(e,p)
			local t=related(e)
			if not t or not plant(t) or not c:IsRelateToEffect(e) then return end
			local continued=false
			for u in aux.Next(Duel.GetMatchingGroup(male,p,M,0,nil)) do
				train(c,t,u,continued)
				continued=true
			end
			if Duel.SelectYesNo(p,aux.Stringid(id,1)) and add(p,function(u) return beast(u) and u:IsType(TYPE_MONSTER) end,D+G) then c:AddCounter(mark,1) end
		end)
		target(e,S,S,plant)
		local function replace(t,p) return t:IsControler(p) and t:IsLocation(S) and beast(t) and t:IsReason(REASON_EFFECT) end
		local b=Effect.CreateEffect(c)
		b:SetType(field+C)
		b:SetCode(EFFECT_DESTROY_REPLACE)
		b:SetRange(F)
		b:SetTarget(function(e,p,g,ep,v,re,r,rp,chk)
			if chk==0 then return c:GetCounter(mark)>0 and g:IsExists(replace,1,nil,p) end
			return Duel.SelectYesNo(p,aux.Stringid(id,2))
		end)
		b:SetValue(function(_,t) return replace(t,c:GetControler()) end)
		b:SetOperation(function(e,p) c:RemoveCounter(p,mark,1,REASON_EFFECT) end)
		c:RegisterEffect(b)
	end
end
function Era.Kaikanju(c,id)
	if id==39890 then
		eff(c,I,H,nil,1,function(e,p) return has(p,D,0,resource) end,function(e,p) add(p,resource) end,
			function(e,p,g,ep,v,re,r,rp,chk)
				if chk==0 then return c:IsAbleToGraveAsCost() end
				Duel.SendtoGrave(c,REASON_COST)
			end)
		eff(c,I,G,nil,2,function(e,p) return c:IsAbleToHand() and has(p,0,M,function(t) return female(t) and not maiden(t) end) end,function(e,p)
			if c:IsRelateToEffect(e) and Duel.SendtoHand(c,nil,REASON_EFFECT)>0 and has(p,G,0,maiden) and Duel.SelectYesNo(p,aux.Stringid(id,0)) then
				Duel.SendtoDeck(pick(p,G,0,maiden),nil,SEQ_DECKSHUFFLE,REASON_EFFECT)
			end
		end)
	elseif id<40000 then attacker(c,id)
	elseif id<60000 then boss(c,id)
	elseif id==79740 then
		local function find(t) return not t:IsCode(id) and (resource(t) or helper(t)) and t:IsAbleToHand() end
		eff(c,T,nil,free,1,function(e,p) return has(p,D,0,find) end,function(e,p) add(p,find) end)
		eff(c,I,G,nil,2,function(e,p) return room(1-p) and has(p,0,D,female) and Duel.IsPlayerCanDraw(p,1) end,function(e,p)
			if summon(e,1-p,female,D) then Duel.Draw(p,1,REASON_EFFECT) end
		end,function(e,p,g,ep,v,re,r,rp,chk)
			if chk==0 then return c:IsAbleToRemoveAsCost() and has(p,H,0,discard) end
			Duel.DiscardHand(p,discard,1,1,REASON_COST+REASON_DISCARD)
			Duel.Remove(c,POS_FACEUP,REASON_COST)
		end)
	elseif id==79741 or id==79742 then facility(c,id)
	elseif id==79743 then
		local e=eff(c,T,nil,free,1,function(e,p) return room(1-p) and has(p,0,G,female) end,function(e,p)
			local a,b=pair(e)
			if not a or Duel.SendtoHand(b,nil,REASON_EFFECT)==0 then return end
			local t=summon(e,1-p,female,G,POS_FACEUP_DEFENSE)
			if t then negate(t,std) Duel.SendtoHand(a,nil,REASON_EFFECT) end
		end,discardOne)
		dual(e,helper,function(t) return except(t) and t:IsAbleToHand() end,G,{0,A})
	elseif id==79744 or id==79745 then
		local wings=id==79745
		local zone=wings and H+D+G+X or 0
		local function choose(t)
			if wings then return female(t) and not maiden(t) and t:IsAbleToRemove() end
			return t:IsFaceup() and not Era.IsFemale(t) and t:IsAbleToGrave()
		end
		local function cost(e,p,g,ep,v,re,r,rp,chk)
			local function ok(t) return helper(t) and t:IsAbleToRemoveAsCost() end
			if chk==0 then return has(p,H,0,ok) end
			Duel.Remove(pick(p,H,0,ok),POS_FACEUP,REASON_COST)
		end
		eff(c,T,nil,free,1,function(e,p)
			return has(p,X,0,function(t) return t:IsCode(59770) end) and has(p,zone,wings and 0 or M,choose)
				and (not wings or room(1-p) and not has(p,0,A,maiden))
		end,function(e,p)
			local t=pick(p,zone,wings and 0 or M,choose)
			if not t then return end
			if wings then
				local code=t:GetCode()
				if Duel.Remove(t,POS_FACEDOWN,REASON_EFFECT)==0 then return end
				local lock=Effect.CreateEffect(c)
				lock:SetType(field)
				lock:SetCode(EFFECT_DISABLE)
				lock:SetTargetRange(A+G+H+LOCATION_REMOVED,A+G+H+LOCATION_REMOVED)
				lock:SetTarget(function(_,u) return u:GetOriginalCode()==code end)
				lock:SetReset(RESET_PHASE+PHASE_END)
				Duel.RegisterEffect(lock,p)
			elseif Duel.SendtoGrave(t,REASON_EFFECT)==0 then return end
			if place(e,p,t) and wings and has(p,D,0,male) and Duel.SelectYesNo(p,aux.Stringid(id,0)) then summon(e,p,male,D) end
		end,wings and discardOne or cost)
		if wings then
			local l=G+LOCATION_REMOVED
			local function host(t) return (not t:IsLocation(LOCATION_REMOVED) or t:IsFaceup()) and female(t) and not maiden(t) end
			eff(c,Q,G,free,2,function(e,p)
				return room(p) and has(p,G,0,male) and has(p,l,l,host) and has(p,G,0,function(t) return t:IsCode(59771) end)
			end,function(e,p)
				local t=pick(p,l,l,host)
				local q=t and place(e,p,t,true)
				if q then q:AddCounter(mark,2*Duel.GetMatchingGroupCount(male,p,G,0,nil)) end
			end,remove)
		end
	elseif id==99615 then
		single(c,EFFECT_TRAP_ACT_IN_HAND,1,nil,function() local p=c:GetControler() return Duel.GetTurnPlayer()==p and Duel.GetFieldGroupCount(p,M,0)==0 end)
		eff(c,T,nil,free,1,function(e,p) return room(1-p) and Duel.GetLocationCount(1-p,S)>0 end,function(e,p)
			local t=Duel.CreateToken(1-p,199615)
			if Duel.SpecialSummon(t,0,p,1-p,false,false,POS_FACEUP_DEFENSE)>0 and seed(c,t,p) then t:AddCounter(mark,3) end
		end)
		eff(c,I,G,nil,2,function(e,p) return room(p) and has(p,H,0,function(t) return beast(t) and t:IsType(TYPE_MONSTER) end) end,function(e,p)
			local t=summon(e,p,beast,H)
			if t then negate(t) end
		end,remove)
	elseif id==199615 then
		local e=eff(c,field+EFFECT_TYPE_TRIGGER_F,S,EVENT_PHASE+PHASE_END,nil,nil,function(e,p)
			if c:GetCounter(mark)>0 then c:RemoveCounter(p,mark,1,REASON_EFFECT) else Duel.SendtoGrave(c,REASON_EFFECT) end
		end)
		e:SetCountLimit(1)
		e:SetCondition(function(_,p) return Duel.GetTurnPlayer()~=p end)
	elseif id==99616 then
		single(c,EFFECT_TRAP_ACT_IN_HAND,1,nil,function() local p=c:GetControler() return main() and Duel.GetTurnPlayer()==p and not has(p,S,S,plant) end)
		local e=eff(c,T,nil,free,1,nil,function(e,p)
			local a,b=pair(e)
			if not a then return end
			if Duel.Destroy(b,REASON_EFFECT)>0 and Era.IsMale(a) and Duel.SelectYesNo(p,aux.Stringid(id,0)) then seed(c,b,p,a) end
			single(a,EFFECT_CANNOT_ATTACK,1,turn)
		end)
		dual(e,function(t) return beast(t) and t:IsFaceup() end,function(t,u) return female(t) and (maiden(t) or t:GetAttack()<=u:GetAttack()) end,M,{0,M})
	end
	if id==79743 or id==79744 or id==99616 then
		local e=eff(c,I,G,nil,2,nil,function(e,p) local a,b=pair(e) if a then train(c,b,a) end end,remove)
		dual(e,male,plant,M,{S,S})
	end
end
end

-- Negustar Xyz monsters share their summon, automatic Tail and response rules.
do
local N={}
Era.Negustar=N
local sources=LOCATION_HAND+LOCATION_ONFIELD+LOCATION_GRAVE
local function material(tc)
	return tc:IsSetCard(SET_GUSTO) or tc:IsSetCard(SET_ANUSPHERE)
end
local function host(tc)
	return tc:IsFaceup() and Era.IsGendered(tc)
end
local function tail(tc,tp)
	local code=tc:GetOriginalCode()
	if code<39550 or code>39553 or tc:IsForbidden()
		or (tc:IsOnField() and tc:IsFacedown()) then return false end
	return (tc:IsLocation(LOCATION_SZONE) or Duel.GetLocationCount(tp,LOCATION_SZONE)>0)
		and tc:CheckUniqueOnField(tp)
		and Duel.IsExistingMatchingCard(host,tp,LOCATION_MZONE,LOCATION_MZONE,1,tc)
end
local function equip(tp,tc,wearer)
	if not Duel.Equip(tp,tc,wearer) then return false end
	local limit=Effect.CreateEffect(tc)
	limit:SetType(EFFECT_TYPE_SINGLE)
	limit:SetCode(EFFECT_EQUIP_LIMIT)
	limit:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	limit:SetReset(RESET_EVENT+RESETS_STANDARD)
	limit:SetValue(function(_,other) return other==wearer end)
	tc:RegisterEffect(limit)
	return true
end
local function automatic(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsFaceup() or Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	local function named(tc)
		return tc:IsCode(e:GetLabel()) and tc:CheckUniqueOnField(tp) and not tc:IsForbidden()
	end
	for _,loc in ipairs({LOCATION_GRAVE,LOCATION_DECK,LOCATION_HAND}) do
		local tc=Duel.GetFirstMatchingCard(aux.NecroValleyFilter(named),tp,loc,0,nil)
		if tc then
			equip(tp,tc,c)
			if loc==LOCATION_DECK then Duel.ShuffleDeck(tp) end
			return
		end
	end
end
local function move(e,tp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	local tc=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(tail),tp,sources,0,1,1,nil,tp):GetFirst()
	if not tc then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	local wearer=Duel.SelectMatchingCard(tp,host,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,tc):GetFirst()
	if not wearer or not equip(tp,tc,wearer) then return end
	local id=e:GetHandler():GetOriginalCode()
	if id==59557 then
		Duel.Recover(tp,wearer:GetAttack(),REASON_EFFECT)
	elseif id==59558 and wearer:IsControler(1-tp) then
		Duel.Destroy(wearer,REASON_EFFECT)
	end
end
local function response(c,code,condition)
	local id=c:GetOriginalCode()
	local e=Effect.CreateEffect(c)
	e:SetDescription(aux.Stringid(id,1))
	e:SetCategory(CATEGORY_EQUIP)
	e:SetType(code==EVENT_CHAINING and EFFECT_TYPE_QUICK_O or EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	if code~=EVENT_CHAINING then e:SetProperty(EFFECT_FLAG_DELAY) end
	e:SetRange(LOCATION_MZONE)
	e:SetCode(code)
	e:SetCountLimit(1,id+10000000)
	e:SetCondition(condition)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(tail,tp,sources,0,1,nil,tp) end
		Duel.SetOperationInfo(0,CATEGORY_EQUIP,nil,1,tp,sources)
	end)
	e:SetOperation(move)
	c:RegisterEffect(e)
end
function N.xyz(c,level,code,chainType,summon,alternate)
	local id=c:GetOriginalCode()
	c:EnableReviveLimit()
	aux.AddXyzProcedure(c,material,level,2,alternate,aux.Stringid(id,3))
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_F)
	e:SetCode(EVENT_SPSUMMON_SUCCESS)
	e:SetCategory(CATEGORY_EQUIP)
	e:SetCountLimit(1,id)
	e:SetLabel(code)
	e:SetCondition(function(e) return e:GetHandler():IsSummonType(SUMMON_TYPE_XYZ) end)
	e:SetOperation(automatic)
	c:RegisterEffect(e)
	if chainType then
		response(c,EVENT_CHAINING,function(e,tp,eg,ep,ev,re,r,rp)
			return rp~=tp and re:IsActiveType(chainType)
		end)
	end
	if summon then
		response(c,summon,function(e,tp,eg)
			return eg:IsExists(function(tc)
				if tc:GetSummonPlayer()==tp then return false end
				local re=tc:GetReasonEffect()
				return id~=59555 or (re and re:IsActiveType(TYPE_SPELL))
			end,1,nil)
		end)
	end
end
local function payment(tc,tp,cost)
	return tc:IsControler(tp) and tc:IsSetCard(SET_ANUSPHERE)
		and ((cost and tc:IsAbleToGraveAsCost()) or (not cost and tc:IsAbleToGrave()))
end
function N.pay(e,tp,check,cost,forceEquip)
	local c=e:GetHandler()
	local reason=cost and REASON_COST or REASON_EFFECT
	local detach=not forceEquip and c:CheckRemoveOverlayCard(tp,1,reason)
	local gear=c:GetEquipGroup():Filter(payment,nil,tp,cost)
	if check then return detach or ((cost or c:GetOverlayCount()==0) and #gear>0) end
	if detach and (not cost or #gear==0 or Duel.SelectYesNo(tp,aux.Stringid(59555,3))) then
		return c:RemoveOverlayCard(tp,1,1,reason)>0
	end
	if #gear==0 or (not cost and c:GetOverlayCount()>0) then return false end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	return Duel.SendtoGrave(gear:Select(tp,1,1,nil),reason)>0
end
function N.ignition(c,category,valid,operation,once,cost)
	local id=c:GetOriginalCode()
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_IGNITION)
	e:SetDescription(aux.Stringid(id,2))
	e:SetRange(LOCATION_MZONE)
	e:SetCategory(category)
	if once then e:SetCountLimit(1,id+20000000) end
	if cost then e:SetCost(cost) end
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return (cost or N.pay(e,tp,true)) and valid(e,tp) end
	end)
	e:SetOperation(function(e,tp)
		if cost or (c:IsRelateToEffect(e) and N.pay(e,tp,false)) then operation(e,tp) end
	end)
	c:RegisterEffect(e)
end
end
