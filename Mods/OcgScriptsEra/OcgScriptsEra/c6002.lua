-- C&C Callsign 03 Akane
local s,id=c6002,6002
function s.initial_effect(c)
	local e=Effect.CreateEffect(c)
	e:SetDescription(aux.Stringid(id,0))
	e:SetType(EFFECT_TYPE_IGNITION)
	e:SetRange(LOCATION_HAND)
	e:SetCountLimit(1,id)
	e:SetCost(s.cost)
	e:SetTarget(s.target)
	e:SetOperation(function(e,tp) Era.MillenniumSelectPlace(e,tp,LOCATION_DECK,s.filter) end)
	c:RegisterEffect(e)
	Era.MillenniumTrigger(c,id,s.destroy,s.damageTarget,CATEGORY_DESTROY+CATEGORY_DAMAGE,false,true,1)
	Era.CCSummon(c,id)
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsDiscardable() end
	Duel.SendtoGrave(c,REASON_COST+REASON_DISCARD)
end
function s.filter(c,tp)
	return not c:IsCode(id) and Era.MillenniumMonster(c,Era.SET_CC) and c:IsCanBePlacedOnField(tp)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_DECK,0,1,nil,tp) end
end
function s.spelltrap(c)
	return c:IsType(TYPE_SPELL+TYPE_TRAP)
end
function s.damageTarget(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	local g=Duel.GetMatchingGroup(s.spelltrap,tp,0,LOCATION_ONFIELD,nil)
	if #g>0 then Duel.SetOperationInfo(0,CATEGORY_DESTROY,g,1,0,0)
	else Duel.SetOperationInfo(0,CATEGORY_DAMAGE,nil,0,1-tp,800) end
end
function s.destroy(e,tp)
	local g=Duel.GetMatchingGroup(s.spelltrap,tp,0,LOCATION_ONFIELD,nil)
	if #g==0 then Duel.Damage(1-tp,800,REASON_EFFECT) return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
	Duel.Destroy(g:Select(tp,1,1,nil),REASON_EFFECT)
end
