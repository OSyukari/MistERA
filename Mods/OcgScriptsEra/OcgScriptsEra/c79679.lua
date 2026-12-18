--Live☆Win Easy Win (eraOCG2 79679)
local s,id=c79679,79679
function s.initial_effect(c)
	--① OPT: Remove 10 Chip Counters from your Channel 777 (79674); destroy up to 2 opp monsters & inflict 2000 dmg, then optionally SS 1 Live☆Win or Evil★Win from GY
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_DESTROY+CATEGORY_DAMAGE+CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetCost(s.cost)
	e1:SetTarget(s.tg)
	e1:SetOperation(s.op)
	c:RegisterEffect(e1)
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	local fc=Duel.GetFieldCard(tp,LOCATION_FZONE,0)
	if chk==0 then return fc and fc:IsFaceup() and fc:IsCode(79674) and fc:IsCanRemoveCounter(tp,COUNTER_CHIP,10,REASON_COST) end
	fc:RemoveCounter(tp,COUNTER_CHIP,10,REASON_COST)
end
function s.tg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_DAMAGE,nil,0,1-tp,2000)
end
function s.spfilter(c,e,tp)
	return (c:IsSetCard(SET_LIVE_WIN) or c:IsSetCard(SET_EVIL_WIN)) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.op(e,tp,eg,ep,ev,re,r,rp)
	local og=Duel.GetFieldGroup(tp,0,LOCATION_MZONE)
	if #og>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
		local dg=og:Select(tp,1,math.min(2,#og),nil)
		Duel.Destroy(dg,REASON_EFFECT)
	end
	Duel.Damage(1-tp,2000,REASON_EFFECT)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
		local g=Duel.GetMatchingGroup(aux.NecroValleyFilter(s.spfilter),tp,LOCATION_GRAVE,0,nil,e,tp)
		if #g>0 and Duel.SelectYesNo(tp,aux.Stringid(id,0)) then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
			local sg=g:Select(tp,1,1,nil)
			Duel.SpecialSummon(sg,0,tp,tp,false,false,POS_FACEUP)
		end
	end
end
