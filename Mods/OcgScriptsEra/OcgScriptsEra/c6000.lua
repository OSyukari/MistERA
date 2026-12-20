-- C&C Callsign 01 Asuna
local s,id=c6000,6000
function s.initial_effect(c)
	local e=Effect.CreateEffect(c)
	e:SetDescription(aux.Stringid(id,0))
	e:SetType(EFFECT_TYPE_IGNITION)
	e:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e:SetRange(LOCATION_HAND)
	e:SetCountLimit(1,id)
	e:SetCondition(function(e,tp)
		return Duel.GetFieldGroupCount(tp,LOCATION_MZONE,0)==0
			or Duel.IsExistingMatchingCard(Era.MillenniumMonster,tp,LOCATION_ONFIELD,0,1,nil)
	end)
	e:SetTarget(Era.MillenniumSelfTarget)
	e:SetOperation(Era.MillenniumSelfSummon)
	c:RegisterEffect(e)
	Era.MillenniumTrigger(c,id,s.send,s.target,CATEGORY_TOGRAVE,true,false,1)
	Era.CCSummon(c,id)
end
function s.filter(c)
	return Era.MillenniumMonster(c,Era.SET_CC) and c:IsAbleToGrave()
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,tp,LOCATION_DECK)
end
function s.send(e,tp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g=Duel.SelectMatchingCard(tp,s.filter,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 then Duel.SendtoGrave(g,REASON_EFFECT) end
end
