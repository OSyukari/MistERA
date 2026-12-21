-- MIA Terminator
local s,id=GetID()
local mia=Era.MIA
function s.initial_effect(c)
	mia.xyz(c,id,5)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_QUICK_O)
	e:SetProperty(EFFECT_FLAG_DAMAGE_STEP+EFFECT_FLAG_DAMAGE_CAL)
	e:SetCode(EVENT_CHAINING)
	e:SetCategory(CATEGORY_NEGATE+CATEGORY_REMOVE)
	e:SetRange(LOCATION_MZONE)
	e:SetCountLimit(1,id)
	e:SetCondition(function(e,tp,eg,ep,ev,re,r,rp)
		return mia.awake(e) and rp~=tp and Duel.IsChainNegatable(ev)
	end)
	e:SetCost(mia.detach)
	e:SetTarget(s.target)
	e:SetOperation(s.negate)
	c:RegisterEffect(e)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_NEGATE,eg,1,0,0)
	if re:GetHandler():IsAbleToRemove() then
		Duel.SetOperationInfo(0,CATEGORY_REMOVE,eg,1,0,0)
	end
end
function s.negate(e,tp,eg,ep,ev,re)
	if not Duel.NegateActivation(ev) then return end
	local tc=re:GetHandler()
	if tc:IsRelateToEffect(re) then Duel.Remove(tc,POS_FACEUP,REASON_EFFECT) end
	mia.drain(e:GetHandler(),tp)
end
