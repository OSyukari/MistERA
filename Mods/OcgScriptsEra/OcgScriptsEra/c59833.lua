-- Verre, Master of Climax Magic (59833)
-- JP 59833_絶頂魔導師ヴェール.ERB
local s,id=GetID()
local SET_CLIMAX_MAGIC=SET_CLIMAX_MAGIC or 0xe65

function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddFusionProcFun2(c,s.mat1,s.mat2,true)
	local ep=Effect.CreateEffect(c)
	ep:SetDescription(aux.Stringid(id,3))
	ep:SetType(EFFECT_TYPE_FIELD)
	ep:SetCode(EFFECT_SPSUMMON_PROC)
	ep:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	ep:SetRange(LOCATION_EXTRA)
	ep:SetCountLimit(1,id+200000,EFFECT_COUNT_CODE_OATH)
	ep:SetCondition(s.altcon)
	ep:SetTarget(s.alttg)
	ep:SetOperation(s.altop)
	ep:SetValue(SUMMON_TYPE_FUSION)
	c:RegisterEffect(ep)
	-- ①: On SS, SS 1 Climax Magic monster from Deck or GY
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.sptg)
	e1:SetOperation(s.spop)
	c:RegisterEffect(e1)
	-- ②: Quick Effect: remove all Spell Counters from any number of cards on field, gain cnt*300 LP; then optionally pay 2000 LP, return self to EX and SS 59835
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_RECOVER+CATEGORY_TOEXTRA+CATEGORY_SPECIAL_SUMMON)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_MZONE)
	e2:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_END_PHASE)
	e2:SetCountLimit(1,id+100000)
	e2:SetTarget(s.drtg)
	e2:SetOperation(s.drop)
	c:RegisterEffect(e2)
end

function s.mat1(c)
	return c:IsSetCard(SET_CLIMAX_MAGIC) and c:IsType(TYPE_FUSION)
end
function s.mat2(c)
	return c:IsSetCard(SET_CLIMAX_MAGIC)
end
function s.altdis(c)
	return (c:IsSetCard(SET_CLIMAX_MAGIC) or Era.IsEraCard(c)) and c:IsType(TYPE_SPELL+TYPE_TRAP) and c:IsDiscardable()
end
function s.altmat(c)
	return c:IsFaceup() and c:IsOriginalType(TYPE_MONSTER) and c:IsReleasable()
end
function s.altpair(g,tp,sc)
	return #g==2 and g:IsExists(function(a) return s.mat1(a) and g:IsExists(s.mat2,1,a) end,1,nil)
		and Duel.GetLocationCountFromEx(tp,tp,g,sc)>0
end
function s.altcon(e,c)
	if not c then return true end
	local tp=c:GetControler()
	return Duel.IsExistingMatchingCard(s.altdis,tp,LOCATION_HAND,0,1,nil)
		and Duel.GetMatchingGroup(s.altmat,tp,LOCATION_ONFIELD,0,nil):CheckSubGroup(s.altpair,2,2,tp,c)
end
function s.alttg(e,tp,eg,ep,ev,re,r,rp,chk,c)
	local mg=Duel.GetMatchingGroup(s.altmat,tp,LOCATION_ONFIELD,0,nil)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RELEASE)
	local sg=mg:SelectSubGroup(tp,s.altpair,true,2,2,tp,c)
	if sg then
		sg:KeepAlive()
		e:SetLabelObject(sg)
		return true
	end
	return false
end
function s.altop(e,tp,eg,ep,ev,re,r,rp,c)
	local sg=e:GetLabelObject()
	if not sg then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DISCARD)
	local dg=Duel.SelectMatchingCard(tp,s.altdis,tp,LOCATION_HAND,0,1,1,nil)
	Duel.SendtoGrave(dg,REASON_COST+REASON_DISCARD)
	c:SetMaterial(sg)
	Duel.Release(sg,REASON_COST+REASON_FUSION+REASON_MATERIAL)
	sg:DeleteGroup()
end

function s.spfilter(c,e,tp)
	return c:IsSetCard(SET_CLIMAX_MAGIC) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
			and Duel.IsExistingMatchingCard(s.spfilter,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,nil,e,tp)
	end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_DECK+LOCATION_GRAVE)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.spfilter),tp,LOCATION_DECK+LOCATION_GRAVE,0,1,1,nil,e,tp)
	if #g>0 then Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP) end
end

function s.ctfilter(c)
	return c:IsFaceup() and c:GetCounter(0x1)>0
end
function s.sandfilter(c,e,tp,mc)
	return c:IsCode(59835) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
		and Duel.GetLocationCountFromEx(tp,tp,mc,c)>0
end
function s.drtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.ctfilter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_RECOVER,nil,0,tp,300)
end
function s.drop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local g=Duel.GetMatchingGroup(s.ctfilter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,nil)
	if #g==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SELECT)
	local sg=g:Select(tp,1,#g,nil)
	local total=0
	for tc in aux.Next(sg) do
		local n=tc:GetCounter(0x1)
		if n>0 and tc:RemoveCounter(tp,0x1,n,REASON_EFFECT) then
			total=total+n
		end
	end
	if total==0 then return end
	Duel.Recover(tp,total*300,REASON_EFFECT)
	if Era.ClimaxMagic.OwnerHasPenis(tp) then
		local trig=Duel.GetLP(tp)>=20000 and "drain_mega" or "drain"
		Era.Trigger(c,trig,c,total,nil,tp)
	end
	if c:IsRelateToEffect(e) and c:IsAbleToExtra() and Duel.CheckLPCost(tp,2000)
		and Duel.IsExistingMatchingCard(s.sandfilter,tp,LOCATION_EXTRA,0,1,nil,e,tp,c)
		and Duel.SelectYesNo(tp,aux.Stringid(id,2)) then
		Duel.PayLPCost(tp,2000)
		if Era.ClimaxMagic.OwnerHasPenis(tp) then
			local trig=Duel.GetLP(tp)>=20000 and "transform_mega" or "transform"
			Era.Trigger(c,trig,c,1,nil,tp)
		end
		if Duel.SendtoDeck(c,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)>0 and c:IsLocation(LOCATION_EXTRA) then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
			local sc=Duel.SelectMatchingCard(tp,s.sandfilter,tp,LOCATION_EXTRA,0,1,1,nil,e,tp,nil):GetFirst()
			if sc then Duel.SpecialSummon(sc,0,tp,tp,false,false,POS_FACEUP) end
		end
	end
end
