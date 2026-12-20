-- Thus Spoke the Rationalist
local s,id=c85900,85900
function s.initial_effect(c)
	local hand=Effect.CreateEffect(c)
	hand:SetType(EFFECT_TYPE_SINGLE)
	hand:SetCode(EFFECT_TRAP_ACT_IN_HAND)
	hand:SetCondition(function(e)
		return Duel.IsExistingMatchingCard(s.seminar,e:GetHandlerPlayer(),LOCATION_SZONE,0,1,nil)
	end)
	c:RegisterEffect(hand)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_ACTIVATE)
	e:SetCode(EVENT_CHAINING)
	e:SetCategory(CATEGORY_DISABLE+CATEGORY_DESTROY)
	e:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e:SetCondition(function(e,tp,eg,ep,ev,re,r,rp) return rp~=tp and Duel.IsChainDisablable(ev) end)
	e:SetCost(s.cost)
	e:SetTarget(s.target)
	e:SetOperation(s.negate)
	c:RegisterEffect(e)
end
function s.seminar(c)
	return c:GetSequence()<5 and Era.MillenniumLink(c,Era.SET_SEMINAR)
end
function s.tribute(c)
	return Era.MillenniumMonster(c) and c:IsReleasable()
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.tribute,tp,LOCATION_ONFIELD,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RELEASE)
	local g=Duel.SelectMatchingCard(tp,s.tribute,tp,LOCATION_ONFIELD,0,1,1,nil)
	Duel.Release(g,REASON_COST)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_DISABLE,eg,1,0,0)
	if re:GetHandler():IsRelateToEffect(re) then Duel.SetOperationInfo(0,CATEGORY_DESTROY,eg,1,0,0) end
end
function s.negate(e,tp,eg,ep,ev,re)
	if Duel.NegateEffect(ev) and re:GetHandler():IsRelateToEffect(re) then Duel.Destroy(re:GetHandler(),REASON_EFFECT) end
end
