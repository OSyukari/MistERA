-- Benedictio
local s,id=GetID()
local tr=Era.Trinity
local clubs={Era.SET_JUSTICETASKFORCE,Era.SET_REMEDIALKNIGHTS,Era.SET_SISTERHOOD}
function s.initial_effect(c)
	c:RegisterEffect(tr.effect(c,1,EFFECT_TYPE_ACTIVATE,EVENT_FREE_CHAIN,nil,s.place,s.canPlace,s.tea,s.cost))
	c:RegisterEffect(tr.effect(c,2,tr.watch,EVENT_SPSUMMON_SUCCESS,LOCATION_GRAVE,s.judgment,s.canJudge,s.ready,s.banish,EFFECT_FLAG_DELAY,id+EFFECT_COUNT_CODE_DUEL))
end
function s.tea(e,tp)
	return Duel.IsExistingMatchingCard(function(c)
		return c:IsFaceup() and c:GetOriginalType()&TYPE_MONSTER~=0 and c:IsSetCard(Era.SET_TEAPARTY)
	end,tp,LOCATION_ONFIELD,0,1,nil)
end
function s.club(c,set) return c:IsSetCard(set) and c:IsType(TYPE_MONSTER) and c:IsAbleToDeckOrExtraAsCost() end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	local g=Group.CreateGroup()
	for _,set in ipairs(clubs) do
		if chk==0 then
			if not Duel.IsExistingMatchingCard(s.club,tp,LOCATION_GRAVE,0,1,nil,set) then return false end
		else
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
			g:Merge(Duel.SelectMatchingCard(tp,s.club,tp,LOCATION_GRAVE,0,1,1,nil,set))
		end
	end
	if chk==0 then return true end
	Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,REASON_COST)
end
function s.unique(c,tp)
	return c:IsSetCard(Era.SET_TEAPARTY) and c:IsType(TYPE_MONSTER)
		and not Duel.IsExistingMatchingCard(function(tc) return tc:IsFaceup() and tc:IsCode(c:GetCode()) end,tp,LOCATION_ONFIELD,0,1,nil)
end
function s.canPlace(e,tp)
	return Duel.GetLocationCount(tp,LOCATION_SZONE)>0 and Duel.IsExistingMatchingCard(s.unique,tp,LOCATION_EXTRA,0,1,nil,tp)
end
function s.place(e,tp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
	local tc=Duel.SelectMatchingCard(tp,s.unique,tp,LOCATION_EXTRA,0,1,1,nil,tp):GetFirst()
	if tc then tr.place(tc,tp) end
	local p=Effect.CreateEffect(e:GetHandler())
	p:SetType(EFFECT_TYPE_FIELD)
	p:SetCode(EFFECT_INDESTRUCTABLE_EFFECT)
	p:SetTargetRange(LOCATION_ONFIELD,0)
	p:SetTarget(function(e,c) return c:IsSetCard(Era.SET_TEAPARTY) end)
	p:SetValue(1)
	p:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(p,tp)
end
function s.ready(e,tp)
	return Duel.GetActivityCount(Duel.GetTurnPlayer(),ACTIVITY_SUMMON)>=3 and Duel.IsExistingMatchingCard(function(c)
		return c:IsFaceup() and c:IsRace(RACE_FAIRY) and c:GetAttack()>=4000
	end,tp,LOCATION_MZONE,0,1,nil)
end
function s.banish(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():IsAbleToRemoveAsCost() end
	Duel.Remove(e:GetHandler(),POS_FACEUP,REASON_COST)
end
function s.fairy(c) return c:IsFaceup() and c:IsRace(RACE_FAIRY) and c:IsType(TYPE_FUSION) end
function s.canJudge(e,tp)
	return Duel.GetLocationCount(tp,LOCATION_SZONE)>0 and Duel.IsExistingMatchingCard(s.fairy,tp,LOCATION_MZONE,0,1,nil)
		and Duel.IsPlayerCanSpecialSummonMonster(tp,106022,Era.SET_TRINITY,TYPE_MONSTER+TYPE_NORMAL+TYPE_TOKEN,3300,3300,9,RACE_FAIRY,ATTRIBUTE_LIGHT,POS_FACEUP,1-tp)
end
function s.judgment(e,tp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
	local tc=Duel.SelectMatchingCard(tp,s.fairy,tp,LOCATION_MZONE,0,1,1,nil):GetFirst()
	if not tc or not tr.place(tc,tp) then return end
	Duel.SendtoGrave(Duel.GetFieldGroup(tp,LOCATION_MZONE,LOCATION_MZONE),REASON_EFFECT)
	if Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0 then
		Duel.SpecialSummon(Duel.CreateToken(tp,106022),0,tp,1-tp,false,false,POS_FACEUP)
	end
	for _,code in ipairs({EFFECT_CANNOT_SUMMON,EFFECT_CANNOT_SPECIAL_SUMMON}) do
		local lock=Effect.CreateEffect(e:GetHandler())
		lock:SetType(EFFECT_TYPE_FIELD)
		lock:SetCode(code)
		lock:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
		lock:SetTargetRange(1,0)
		lock:SetReset(RESET_PHASE+PHASE_END)
		Duel.RegisterEffect(lock,tp)
	end
end
