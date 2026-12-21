-- Ɽꓤ Unit InterdictoⱤꓤ
local s,id=GetID()
local R=Era.Rogue
local pool=LOCATION_GRAVE+LOCATION_REMOVED
function s.recover(c)
	return R.rogue(c) and c:IsAbleToHand() and (c:IsLocation(LOCATION_GRAVE) or c:IsFaceup())
end
function s.initial_effect(c)
	local e=R.effect(c,EFFECT_TYPE_IGNITION,nil,LOCATION_MZONE,0)
	e:SetCountLimit(1)
	e:SetCategory(CATEGORY_TOHAND)
	e:SetCost(R.lockCost)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(s.recover,tp,pool,0,1,nil) end
		Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,pool)
	end)
	e:SetOperation(function(e,tp)
		Era.Trigger(c,"recover",c)
		R.take(tp,Duel.GetMatchingGroup(s.recover,tp,pool,0,nil))
	end)
	c:RegisterEffect(e)
	local f=R.effect(c,EFFECT_TYPE_QUICK_O,EVENT_CHAINING,LOCATION_MZONE,1,id)
	f:SetCategory(CATEGORY_DISABLE)
	f:SetCondition(function(e,tp,eg,ep,ev,re,r,rp) return rp~=tp and Duel.IsChainDisablable(ev) end)
	f:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return R.count(tp,R.ready)>0 end
		Duel.SetOperationInfo(0,CATEGORY_DISABLE,eg,1,0,0)
	end)
	f:SetOperation(function(e,tp,eg,ep,ev)
		if R.count(tp,R.ready)>0 and R.lock(c,tp,1,1)>0 then
			Era.Trigger(c,"negate",c)
			Duel.NegateEffect(ev)
		end
	end)
	c:RegisterEffect(f)
end
