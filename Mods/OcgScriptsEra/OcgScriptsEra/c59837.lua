-- Climax Magic King You (59837)
-- JP 59837_絶頂魔導王あなたマン.ERB
local s,id=GetID()
local SET_CLIMAX_MAGIC=SET_CLIMAX_MAGIC or 0xe65

function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddFusionProcCodeFunRep(c,9990,s.femmat,1,99,true,true)
	-- Also treated as "Duelist" (9990)
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetProperty(EFFECT_FLAG_SINGLE_RANGE+EFFECT_FLAG_CANNOT_DISABLE)
	e0:SetCode(EFFECT_ADD_CODE)
	e0:SetRange(LOCATION_MZONE+LOCATION_GRAVE+LOCATION_EXTRA+LOCATION_REMOVED+LOCATION_SZONE)
	e0:SetValue(9990)
	c:RegisterEffect(e0)
	-- Track number of Fusion Materials used
	local em=Effect.CreateEffect(c)
	em:SetType(EFFECT_TYPE_SINGLE)
	em:SetCode(EFFECT_MATERIAL_CHECK)
	em:SetValue(s.valcheck)
	c:RegisterEffect(em)
	-- ①: ATK/DEF = Fusion Material count * 500
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetCode(EFFECT_SET_ATTACK)
	e1:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCondition(function(e) return e:GetHandler():GetFlagEffect(id)>0 end)
	e1:SetValue(function(e) return (e:GetHandler():GetFlagEffectLabel(id) or 0)*500 end)
	c:RegisterEffect(e1)
	local e1b=e1:Clone()
	e1b:SetCode(EFFECT_SET_DEFENSE)
	c:RegisterEffect(e1b)
	-- ②a (3+): When opponent activates a card/effect, shuffle 1 E.R.A Normal/Quick-Play Spell or Normal Trap from GY to Deck and apply its activation effect
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,0))
	e2:SetCategory(CATEGORY_TODECK)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_CHAINING)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,id+100000)
	e2:SetCondition(s.cpcon)
	e2:SetTarget(s.cptg)
	e2:SetOperation(s.cpop)
	c:RegisterEffect(e2)
	-- ②b (6+): Ignition: SS 1 Female monster from Deck or Extra Deck
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,1))
	e3:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e3:SetType(EFFECT_TYPE_IGNITION)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1,id+200000)
	e3:SetCondition(function(e) return (e:GetHandler():GetFlagEffectLabel(id) or 0)>=6 end)
	e3:SetTarget(s.sptg)
	e3:SetOperation(s.spop)
	c:RegisterEffect(e3)
	-- ②c (20+): On Fusion Summon (cannot be chained to): win Duel, or enslave Female opponent duelist as 159837 in their S/T Zone
	local e4=Effect.CreateEffect(c)
	e4:SetDescription(aux.Stringid(id,2))
	e4:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_F)
	e4:SetCode(EVENT_SPSUMMON_SUCCESS)
	e4:SetCountLimit(1,id)
	e4:SetCondition(s.wincon)
	e4:SetTarget(s.wintg)
	e4:SetOperation(s.winop)
	c:RegisterEffect(e4)
end

function s.femmat(c)
	return Era.IsFemale(c)
end
function s.valcheck(e,c)
	local ct=c:GetMaterialCount()
	if ct>0 then
		c:RegisterFlagEffect(id,RESET_EVENT+RESETS_STANDARD-RESET_TOFIELD,EFFECT_FLAG_CANNOT_DISABLE,1,ct)
	end
end

function s.cpcon(e,tp,eg,ep,ev,re,r,rp)
	return rp==1-tp and (e:GetHandler():GetFlagEffectLabel(id) or 0)>=3
end
function s.cpfilter(c)
	return Era.ClimaxMagic.IsCopyableST(c,false) and c:IsAbleToDeck()
end
function s.cptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.cpfilter,tp,LOCATION_GRAVE,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TODECK,nil,1,tp,LOCATION_GRAVE)
end
function s.cpop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local tc=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.cpfilter),tp,LOCATION_GRAVE,0,1,1,nil):GetFirst()
	if tc and Duel.SendtoDeck(tc,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)>0 then
		Era.ClimaxMagic.ApplySTEffect(tc,e,tp,eg,ep,ev,re,r,rp)
	end
end

function s.spfilter(c,e,tp)
	if not Era.IsFemale(c) or not c:IsCanBeSpecialSummoned(e,0,tp,false,false) then return false end
	if c:IsLocation(LOCATION_EXTRA) then return Era.GetLocationCountFromExFree(tp,tp,nil,c)>0 end
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.spfilter,tp,LOCATION_DECK+LOCATION_EXTRA,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_DECK+LOCATION_EXTRA)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local sc=Duel.SelectMatchingCard(tp,s.spfilter,tp,LOCATION_DECK+LOCATION_EXTRA,0,1,1,nil,e,tp):GetFirst()
	if sc then Era.SpecialSummonFromExFree(sc,0,tp,tp,false,false,POS_FACEUP) end
end

function s.wincon(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	return c:IsSummonType(SUMMON_TYPE_FUSION) and (c:GetFlagEffectLabel(id) or 0)>=20
end
function s.wintg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetChainLimit(aux.FALSE)
end
function s.winop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local oppFem=Era.IsFemaleOpponentDuelist(tp)
	local g=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and Era.IsFemale(tc) end,tp,0,LOCATION_MZONE,nil)
	local idx=0
	for tc in aux.Next(g) do
		idx=idx+1
		local frame=idx>1 and 1 or 0
		Era.Trigger(c,"harem_monster",tc,#g+(oppFem and 1 or 0),nil,tp,frame)
	end
	if oppFem and Duel.GetLocationCount(1-tp,LOCATION_SZONE)>0 then
		Era.Trigger(c,"harem_duelist",nil,#g+1,nil,tp,idx>0 and 1 or 0)
		local tk=Duel.CreateToken(1-tp,159837)
		if Duel.MoveToField(tk,tp,1-tp,LOCATION_SZONE,POS_FACEUP,true) then
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
			e1:SetCode(EFFECT_CHANGE_TYPE)
			e1:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
			tk:RegisterEffect(e1,true)
			local dcode=Era.DuelistCode(1-tp)
			if dcode and dcode>0 then
				Era.SetStoredCharacter(tk,c,dcode,1-tp)
			end
		end
	else
		Duel.Win(tp,0x20)
	end
end
