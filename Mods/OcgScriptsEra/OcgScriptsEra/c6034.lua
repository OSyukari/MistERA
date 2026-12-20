-- Prefect Team Head Hina
local s,G=c6034,Era.Gehenna
function s.initial_effect(c)
	G.track()
	c:SetUniqueOnField(1,0,6034)
	c:EnableReviveLimit()
	aux.AddXyzProcedure(c,aux.FilterBoolFunction(Card.IsRace,RACE_FIEND),10,2)
	local alt=Effect.CreateEffect(c)
	alt:SetType(EFFECT_TYPE_FIELD)
	alt:SetCode(EFFECT_SPSUMMON_PROC)
	alt:SetProperty(EFFECT_FLAG_UNCOPYABLE)
	alt:SetRange(LOCATION_EXTRA)
	alt:SetDescription(aux.Stringid(6034,0))
	alt:SetCondition(s.condition)
	alt:SetTarget(s.altTarget)
	alt:SetOperation(s.altOp)
	alt:SetValue(SUMMON_TYPE_XYZ)
	alt:SetCountLimit(1,306034)
	c:RegisterEffect(alt)
	G.effect(c,1,EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O,EVENT_SPSUMMON_SUCCESS,nil,CATEGORY_ATKCHANGE,
		function(e) return e:GetHandler():IsSummonType(SUMMON_TYPE_XYZ) end,nil,nil,s.boost,EFFECT_FLAG_DELAY)
	for _,code in ipairs({EFFECT_INDESTRUCTABLE_BATTLE,EFFECT_INDESTRUCTABLE_EFFECT,EFFECT_PIERCE}) do
		local e=Effect.CreateEffect(c)
		e:SetType(EFFECT_TYPE_SINGLE)
		e:SetCode(code)
		e:SetValue(1)
		c:RegisterEffect(e)
	end
	local atk=Effect.CreateEffect(c)
	atk:SetType(EFFECT_TYPE_FIELD)
	atk:SetRange(LOCATION_MZONE)
	atk:SetCode(EFFECT_CANNOT_ATTACK_ANNOUNCE)
	atk:SetTargetRange(LOCATION_MZONE,0)
	atk:SetTarget(function(e,tc) return tc~=e:GetHandler() end)
	c:RegisterEffect(atk)
	local exit=G.effect(c,3,EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O,EVENT_LEAVE_FIELD,nil,CATEGORY_SPECIAL_SUMMON,
		nil,s.cost,s.target,s.revive,EFFECT_FLAG_DELAY+EFFECT_FLAG_DAMAGE_STEP)
	local banished=exit:Clone()
	banished:SetCode(EVENT_REMOVE)
	banished:SetCondition(function(e) return not e:GetHandler():IsPreviousLocation(LOCATION_ONFIELD) end)
	c:RegisterEffect(banished)
end
function s.payment(c)
	return c:IsSetCard(Era.SET_GEHENNA) and not c:IsSetCard(Era.SET_PREFECTTEAM) and c:IsDestructable()
end
function s.room(g,tp,c)
	return Duel.GetLocationCountFromEx(tp,tp,g,c)>0
end
function s.condition(e,c,og)
	if not c then return true end
	if og or G.destroyed()<5 then return false end
	local tp=c:GetControler()
	local g=Duel.GetMatchingGroup(s.payment,tp,LOCATION_ONFIELD,0,nil)
	return g:CheckSubGroup(s.room,1,#g,tp,c)
end
function s.altTarget(e,tp,eg,ep,ev,re,r,rp,chk,c)
	local g=Duel.GetMatchingGroup(s.payment,tp,LOCATION_ONFIELD,0,nil)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
	local sg=g:SelectSubGroup(tp,s.room,true,1,#g,tp,c)
	if not sg then return false end
	sg:KeepAlive()
	e:SetLabelObject(sg)
	return true
end
function s.altOp(e)
	local sg=e:GetLabelObject()
	Duel.Destroy(sg,REASON_COST)
	sg:DeleteGroup()
end
function s.boost(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsFaceup() then return end
	Era.AddXyzMaterial(c,tp,G.destroyed())
	G.single(c,c,EFFECT_UPDATE_ATTACK,c:GetOverlayCount()*500)
	G.endPhase(c,tp,true)
end
function s.returnable(c)
	return c:IsCode(6034) and c:IsAbleToExtraAsCost() and (not c:IsLocation(LOCATION_REMOVED) or c:IsFaceup())
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.returnable,tp,LOCATION_GRAVE+LOCATION_REMOVED,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local g=Duel.SelectMatchingCard(tp,s.returnable,tp,LOCATION_GRAVE+LOCATION_REMOVED,0,1,1,nil)
	Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,REASON_COST)
end
function s.xyz(c,e,tp)
	return c:IsSetCard(Era.SET_GEHENNA) and c:IsType(TYPE_XYZ) and c:GetRank()<=6
		and not Duel.IsExistingMatchingCard(Card.IsCode,tp,LOCATION_ONFIELD,0,1,nil,c:GetCode())
		and c:IsCanBeSpecialSummoned(e,0,tp,true,false)
end
function s.pair(g,tp)
	if g:GetClassCount(Card.GetCode)~=2 then return false end
	local extra=g:FilterCount(Card.IsLocation,nil,LOCATION_EXTRA)
	local free=Duel.GetLocationCount(tp,LOCATION_MZONE)
	return free>=2-extra and (extra==0 or Duel.GetLocationCountFromEx(tp,tp,nil,TYPE_XYZ)>=extra)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		local g=Duel.GetMatchingGroup(s.xyz,tp,LOCATION_GRAVE+LOCATION_EXTRA,0,nil,e,tp)
		return not Duel.IsPlayerAffectedByEffect(tp,59822133) and g:CheckSubGroup(s.pair,2,2,tp)
	end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,2,tp,LOCATION_GRAVE+LOCATION_EXTRA)
end
function s.revive(e,tp)
	if Duel.IsPlayerAffectedByEffect(tp,59822133) then return end
	local g=Duel.GetMatchingGroup(aux.NecroValleyFilter(s.xyz),tp,LOCATION_GRAVE+LOCATION_EXTRA,0,nil,e,tp)
	if not g:CheckSubGroup(s.pair,2,2,tp) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local sg=g:SelectSubGroup(tp,s.pair,false,2,2,tp)
	if Duel.SpecialSummon(sg,0,tp,tp,true,false,POS_FACEUP)>0 then
		for tc in aux.Next(Duel.GetOperatedGroup()) do Era.AddXyzMaterial(tc,tp,1) end
	end
end
