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
SET_TEARLAMENTS=0x181        --ティアラメンツ (official OCG Tearlaments setcode)
SET_WATERKIN=0xe2d           --水眷 (ERA Waterkin umbrella archetype)
SET_JOY_SONG_WATERKIN=0x1e2d --歡歌水眷 (ERA Joy-Song Waterkin, counts as SET_WATERKIN)
SET_LEWD_SONG_WATERKIN=0x2e2d --淫歌水眷 (ERA Lewd-Song Waterkin, counts as SET_WATERKIN)
SET_WATERKIN_LEWDGEAR=0x3e2d --水眷淫装 (ERA Waterkin Lewdgear, counts as SET_WATERKIN)
SET_PINZHEN=0xe2e            --嬪鎮 / 嫔镇 (ERA Pinzhen archetype)
SET_LUST_CARVING=0xe2f       --刻淫 (ERA Lust-Carving archetype)
SET_PARASITE=0xe30           --パラサイト (ERA Parasite archetype)
SET_NINJA=0x2b               --忍者 (official OCG Ninja setcode)
SET_MACHINA=0x36             --マシンナーズ (official OCG Machina setcode)
SET_VAMPIRE=0x8e             --ヴァンパイア (official OCG Vampire setcode)
SET_MALISS=0x1bf             --M∀LICE (official OCG Maliss setcode)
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
--The card a token or transformed monster stands for (its linked character): flag labels.
ERA_FLAG_ORIGIN_CODE=0xe0e1
ERA_FLAG_ORIGIN_OWNER=0xe0e2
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
function Era.SetOrigin(c,code,owner,reset)
	local r=reset or 0
	c:ResetFlagEffect(ERA_FLAG_ORIGIN_CODE)
	c:ResetFlagEffect(ERA_FLAG_ORIGIN_OWNER)
	c:RegisterFlagEffect(ERA_FLAG_ORIGIN_CODE,r,EFFECT_FLAG_CANNOT_DISABLE,1,code)
	c:RegisterFlagEffect(ERA_FLAG_ORIGIN_OWNER,r,EFFECT_FLAG_CANNOT_DISABLE,1,owner)
end
function Era.HasCharacter(code)
	return EraCharacterTable and EraCharacterTable[code]==true
end

---Stores a character (code, owner) inside card c (e.g. Princess Goblin / Diabell Riders).
---Persists across zones (field, GY, Banished, Extra Deck) until overwritten by another call.
function Era.SetStoredCharacter(c,source,code,owner)
	Era.SetOrigin(c,code,owner)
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

---Gender: linked character's gender at duel start (EraGenderTable, generated by the host), then card effects.
function Era.BaseGender(c)
	local g=EraGenderTable and EraGenderTable[Era.OriginCode(c)]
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
	Stage.Notify("duel:0:obtain_card",tp,code,0,1,owner,code)
end

---Ownership rewrite (持ち主を自分に書き換える): when tc is owned by opponent, banishes opponent's original card
---face-down, creates a copy owned by tp preserving original character identity, and notifies Unity ("obtain_card").
---Returns the new copy (or tc itself if already owned by tp).
function Era.StealOwnership(tp,tc)
	if not tc then return nil end
	if tc:GetOwner()==tp then return tc end
	local code=tc:GetOriginalCode()
	local origCode=Era.OriginCode(tc)
	local origOwner=Era.OriginOwner(tc)
	if Duel.Remove(tc,POS_FACEDOWN,REASON_RULE)==0 then return nil end
	local copy=Duel.CreateToken(tp,code)
	Era.SetOrigin(copy,origCode,origOwner)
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
	Era._arousedCodes=Era._arousedCodes or {}
	local code=Era.OriginCode(c)
	Era._arousedCodes[code]=Era.OriginOwner(c)
	local src=doer or source or c
	Stage.Notify("duel:0:arousal_set",c:GetControler(),Era.OriginCode(src),0,1,Era.OriginOwner(c),code)
	return true
end

function Era.SyncArousalClear()
	if not Era._arousedCodes then return end
	local active={}
	for p=0,1 do
		local g=Duel.GetMatchingGroup(Era.IsAroused,p,LOCATION_MZONE,0,nil)
		for tc in aux.Next(g) do
			active[Era.OriginCode(tc)]=true
		end
	end
	for code,owner in pairs(Era._arousedCodes) do
		if not active[code] then
			Era._arousedCodes[code]=nil
			Stage.Notify("duel:0:arousal_clear",owner,code,0,1,owner,code)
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

---Generates a random EraMindControl Spell (79840-79848) into opponent's hand.
function Era.GenerateMC(tp,source)
	local seed=Duel.GetTurnCount()+Duel.GetFieldGroupCount(tp,0xff,0xff)+(source and source:GetFieldID() or 0)
	local code=79840+(seed%9)
	local mc=Duel.CreateToken(1-tp,code)
	if mc then
		Duel.SendtoHand(mc,1-tp,REASON_EFFECT)
	end
	return mc
end

---Shared helper for EraMindControl Spells (79840-79848).
function Era.InitMCSpell(c,id)
	--① Activate: 500 burn to activator, opponent draws 1, fire MC event
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_DAMAGE+CATEGORY_DRAW)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return true end
		Duel.SetOperationInfo(0,CATEGORY_DAMAGE,nil,0,tp,500)
		Duel.SetOperationInfo(0,CATEGORY_DRAW,nil,0,1-tp,1)
	end)
	e1:SetOperation(function(e,tp,eg,ep,ev,re,r,rp)
		Duel.Damage(tp,500,REASON_EFFECT)
		Duel.Draw(1-tp,1,REASON_EFFECT)
		Era.Trigger(e:GetHandler(),"control",nil,0,e:GetHandler())
	end)
	c:RegisterEffect(e1)
	--② End Phase while in hand (mandatory): take 100 damage x number of MC cards in hand
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e2:SetCode(EVENT_PHASE+PHASE_END)
	e2:SetRange(LOCATION_HAND)
	e2:SetCountLimit(1,id)
	e2:SetCondition(function(e,tp,eg,ep,ev,re,r,rp) return Duel.GetTurnPlayer()==tp end)
	e2:SetOperation(function(e,tp,eg,ep,ev,re,r,rp)
		local ct=Duel.GetMatchingGroupCount(Card.IsSetCard,tp,LOCATION_HAND,0,nil,SET_MC)
		if ct>0 then Duel.Damage(tp,ct*100,REASON_EFFECT) end
	end)
	c:RegisterEffect(e2)
end

---Duel event for the existing EraDuel events (Data/Events/.../EraDuel_*_Events.json, trigger OnDuelEffect, keyed by
---duelCardId + duelTrigger). Unity resolves the characters from (owner, code) and runs the event on committed moves.
---Notify id "duel:<cardId>:<trigger>", params: owner seat, source code (doer or c), counters, target count, (owner, code) pairs.
function Era.Trigger(c,trigger,targets,counters,doer)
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
	Stage.Notify("duel:"..c:GetOriginalCode()..":"..trigger,c:GetControler(),table.unpack(params))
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
	local code,owner=Era.OriginCode(tc),Era.OriginOwner(tc)
	local zone=1<<tc:GetSequence()
	if tc:GetControler()~=tp then zone=0x1f end
	local token=Duel.CreateToken(tp,Era.SlaveTokenCode(tc))
	if Duel.Remove(tc,POS_FACEDOWN,REASON_RULE)==0 then return nil end
	if Duel.SpecialSummonStep(token,0,tp,tp,true,false,POS_FACEUP_DEFENSE,zone) then
		Duel.SpecialSummonComplete()
		Era.SetStoredCharacter(token,token,code,owner)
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
	if EraCardTable and (EraCardTable[c:GetOriginalCode()] or EraCardTable[Era.OriginCode(c)]) then
		return true
	end
	return c:IsSetCard(SET_SLAVE) or c:IsSetCard(SET_DOGMARRA)
		or c:IsSetCard(SET_VIRTUOUS_MAIDEN) or c:IsSetCard(SET_BYSTIAL_HOST)
		or c:IsSetCard(SET_CRYSISTER) or c:IsSetCard(SET_CATHARSISTER) or c:IsSetCard(SET_EVIL_SPIRIT)
		or c:IsSetCard(SET_MAD_MACHINE) or c:IsSetCard(SET_MC) or c:IsSetCard(SET_A_SKY_STRIKER) or c:IsSetCard(SET_DOT_ZIN)
		or c:IsSetCard(SET_INDECENTURION) or c:IsSetCard(SET_SHADDOLL_ERA) or c:IsSetCard(SET_SEX_PATRON)
		or c:IsSetCard(SET_PINZHEN)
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
	Stage.Notify("duel:0:"..trigger,tp,table.unpack(params))
end

local MAT_ALBAZ={68468459}
local MAT_ALUBER={62962630,45005708}
local MAT_ECCLESIA_PURE={60303688,55273560}
local MAT_ECCLESIA_SLAVE={39630}
local MAT_EXO_ELIS={16474916}
local MAT_EXO_STELLA={43863925}
local MAT_EXO_SOPHIA={5352328}
local MAT_EXO_IRENE={79858629}
local MAT_EXO_MARTHA={37343995}
local MAT_CRY_ELIS={39780}
local MAT_CRY_STELLA={39781}
local MAT_CRY_SOPHIA={39782}
local MAT_CRY_IRENE={39783}
local MAT_CRY_MARTHA={59780}
local MAT_ANY_ELIS={16474916,39780}
local MAT_ANY_STELLA={43863925,39781}
local MAT_ANY_SOPHIA={79858629,39782}
local MAT_ANY_IRENE={5352328,39783}

local function checkMaterialEventForCard(sc)
	if not sc or not sc:IsFaceup() then return end
	local mg=sc:GetMaterial()
	if (not mg or #mg==0) and sc:IsType(TYPE_XYZ) then mg=sc:GetOverlayGroup() end
	if not mg or #mg==0 then return end
	local tp=sc:GetSummonPlayer()
	local kind=matSummonKind(sc)
	local matched=false

	--1. Single-material Exosister / Crysister Xyz transformations
	if matHasCode(sc,{42741437}) then
		local exo=matFind(mg,MAT_EXO_ELIS)
		if exo then matEmit(tp,"mat_exo_elis",exo,{sc},kind); matched=true
		else
			local cry=matFind(mg,MAT_CRY_ELIS)
			if cry then matEmit(tp,"mat_cry_elis",cry,{sc},kind); matched=true end
		end
	elseif matHasCode(sc,{78135071}) then
		local exo=matFind(mg,MAT_EXO_STELLA)
		if exo then matEmit(tp,"mat_exo_stella",exo,{sc},kind); matched=true
		else
			local cry=matFind(mg,MAT_CRY_STELLA)
			if cry then matEmit(tp,"mat_cry_stella",cry,{sc},kind); matched=true end
		end
	elseif matHasCode(sc,{41524885}) then
		local exo=matFind(mg,MAT_EXO_SOPHIA)
		if exo then matEmit(tp,"mat_exo_sophia",exo,{sc},kind); matched=true
		else
			local cry=matFind(mg,MAT_CRY_SOPHIA)
			if cry then matEmit(tp,"mat_cry_sophia",cry,{sc},kind); matched=true end
		end
	elseif matHasCode(sc,{5530780}) then
		local exo=matFind(mg,MAT_EXO_IRENE)
		if exo then matEmit(tp,"mat_exo_irene",exo,{sc},kind); matched=true
		else
			local cry=matFind(mg,MAT_CRY_IRENE)
			if cry then matEmit(tp,"mat_cry_irene",cry,{sc},kind); matched=true end
		end
	elseif matHasCode(sc,{42104}) then
		local exo=matFind(mg,MAT_EXO_MARTHA)
		if exo then matEmit(tp,"mat_exo_martha",exo,{sc},kind); matched=true end
	end

	--2. Fiendsmith Crysister (59784) + Fiendsmith Engraver (60764609)
	if matHasCode(sc,{59784}) then
		local fs=matFind(mg,{60764609})
		if fs then matEmit(tp,"mat_fiendsmith_crysister",fs,{sc},kind); matched=true end
	end

	--3. Catharsister Marfas (59783) + Crysister Martha (59780) + Elistella (59781) + Sophirene (59782)
	if matHasCode(sc,{59783}) then
		local martha=matFind(mg,MAT_CRY_MARTHA)
		local elis=matFind(mg,{59781})
		local soph=matFind(mg,{59782})
		if martha and elis and soph then
			Era.SetMatEvent(sc)
			matEmit(tp,"mat_catharsister_marfas",martha,{elis,soph},kind)
			matched=true
		end
	end

	--4. Catharsister Elistella (59781) + Elis + Stella
	if matHasCode(sc,{59781}) then
		local elis=matFind(mg,MAT_ANY_ELIS)
		local stella=matFind(mg,MAT_ANY_STELLA)
		if elis and stella then
			Era.SetMatEvent(sc)
			matEmit(tp,"mat_catharsister_elistella",elis,{stella},kind)
			matched=true
		end
	end

	--5. Catharsister Sophirene (59782) + Sophia + Irene
	if matHasCode(sc,{59782}) then
		local sophia=matFind(mg,MAT_ANY_SOPHIA)
		local irene=matFind(mg,MAT_ANY_IRENE)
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

	--7. Albaz + Ecclesia (any summon)
	local albaz=matFind(mg,MAT_ALBAZ)
	if albaz then
		local ecc=matFind(mg,MAT_ECCLESIA_PURE)
		if ecc then
			matEmit(tp,"mat_albaz_ecclesia",albaz,{ecc},kind)
			matched=true
		end
	end

	--8. Aluber + Ecclesia (Slave 39630 takes priority over pure Ecclesia)
	local aluber=matFind(mg,MAT_ALUBER)
	if aluber then
		local slaveEcc=matFind(mg,MAT_ECCLESIA_SLAVE)
		if slaveEcc then
			matEmit(tp,"mat_aluber_ecclesia_slave",aluber,{slaveEcc},kind)
			matched=true
		else
			local pureEcc=matFind(mg,MAT_ECCLESIA_PURE)
			if pureEcc then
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

--Sky Striker Ace Link-1 (Kagari, Shizuku, Hayate, Kaina, Amatsu) and Link-2 Zeke pilot inheritance.
local SKY_STRIKER_L1={[63288573]=true,[90673288]=true,[8491308]=true,[12421694]=true,[25072579]=true}
local SKY_STRIKER_ZEKE=75147529
local SKY_STRIKER_RAYE=26077387
local SKY_STRIKER_ROZE=37351133

local function applyPilotInheritance(sc)
	if not sc or not sc:IsFaceup() or not sc:IsSummonType(SUMMON_TYPE_LINK) then return end
	local orig=sc:GetOriginalCode()
	local isL1=SKY_STRIKER_L1[orig]==true
	local isZeke=(orig==SKY_STRIKER_ZEKE)
	if not isL1 and not isZeke then return end
	--Clear any stale pilot flags from a previous summon of this card
	sc:ResetFlagEffect(ERA_FLAG_ORIGIN_CODE)
	sc:ResetFlagEffect(ERA_FLAG_ORIGIN_OWNER)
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
	local e=Effect.GlobalEffect()
	e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e:SetCode(EVENT_SPSUMMON_SUCCESS)
	e:SetOperation(function(e,tp,eg,ep,ev,re,r,rp)
		for sc in aux.Next(eg) do
			applyPilotInheritance(sc)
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

function Era.WaterKinEquip(tp,tc,ec,fromActive)
	if not tc or not tc:IsFaceup() or not tc:IsLocation(LOCATION_MZONE) then return false end
	if not ec or ec:IsForbidden() then return false end
	if not fromActive and Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return false end
	if fromActive then ec:CancelToGrave() end
	if not Duel.Equip(tp,ec,tc,true) then return false end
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
