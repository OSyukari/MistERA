-- Ɽꓤubidium
local s,id=GetID()
local R=Era.Rogue
function s.initial_effect(c)
	local e=R.effect(c,EFFECT_TYPE_QUICK_O,EVENT_CHAINING,LOCATION_HAND,0,id)
	e:SetCategory(CATEGORY_NEGATE+CATEGORY_DESTROY)
	e:SetProperty(EFFECT_FLAG_DAMAGE_STEP+EFFECT_FLAG_DAMAGE_CAL)
	e:SetCondition(function(e,tp,eg,ep,ev,re,r,rp)
		return rp~=tp and re:IsActiveType(TYPE_SPELL+TYPE_TRAP) and Duel.IsChainNegatable(ev)
			and Duel.IsExistingMatchingCard(R.master,tp,LOCATION_MZONE,0,1,nil)
	end)
	e:SetCost(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return c:IsAbleToGraveAsCost() end
		Duel.SendtoGrave(c,REASON_COST)
	end)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return true end
		Duel.SetOperationInfo(0,CATEGORY_NEGATE,eg,1,0,0)
		Duel.SetOperationInfo(0,CATEGORY_DESTROY,eg,1,0,0)
	end)
	e:SetOperation(function(e,tp,eg,ep,ev,re)
		if Duel.NegateActivation(ev) and re:GetHandler():IsRelateToEffect(re) then Duel.Destroy(eg,REASON_EFFECT) end
	end)
	c:RegisterEffect(e)
end
