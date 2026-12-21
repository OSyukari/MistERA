-- OMEGA FaⱤꓤ
local s,id=GetID()
local R=Era.Rogue
function s.search(c) return R.rogue(c) and c:IsAbleToHand() end
function s.initial_effect(c)
	Duel.AddCustomActivityCounter(39895,ACTIVITY_SPSUMMON,R.rogue)
	local e=R.effect(c,EFFECT_TYPE_ACTIVATE,EVENT_FREE_CHAIN,nil,0,id)
	e:SetCategory(CATEGORY_TOGRAVE+CATEGORY_TOHAND+CATEGORY_SEARCH+CATEGORY_POSITION)
	e:SetCost(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return R.canRestrict(tp) end
		R.restrict(c,tp)
	end)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(R.millable,tp,LOCATION_DECK+LOCATION_EXTRA,0,1,nil,false)
			and Duel.IsExistingMatchingCard(s.search,tp,LOCATION_DECK,0,1,nil) end
		Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,tp,LOCATION_DECK+LOCATION_EXTRA)
		Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
	end)
	e:SetOperation(function(e,tp)
		if not R.mill(e,tp,false) then return end
		local g=Duel.GetMatchingGroup(s.search,tp,LOCATION_DECK,0,nil)
		if #g==0 then return end
		R.take(tp,g)
		if Duel.IsExistingMatchingCard(R.flip,tp,0,LOCATION_MZONE,1,nil) and Duel.SelectYesNo(tp,aux.Stringid(id,2)) then
			Duel.BreakEffect()
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEDOWN)
			local target=Duel.SelectMatchingCard(tp,R.flip,tp,0,LOCATION_MZONE,1,1,nil)
			Duel.ChangePosition(target,POS_FACEDOWN_DEFENSE)
		end
	end)
	c:RegisterEffect(e)
	local f=R.effect(c,EFFECT_TYPE_QUICK_O,EVENT_FREE_CHAIN,LOCATION_GRAVE,1,id+100000)
	f:SetCondition(function() return Duel.IsMainPhase() end)
	f:SetCost(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return c:IsAbleToRemoveAsCost() end
		Duel.Remove(c,POS_FACEUP,REASON_COST)
	end)
	f:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return R.count(tp,R.locked)>0 end
	end)
	f:SetOperation(function(e,tp)
		if R.count(tp,R.locked)==0 then return end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
		Duel.ChangePosition(Duel.SelectMatchingCard(tp,R.locked,tp,LOCATION_SZONE,0,1,1,nil),POS_FACEUP_ATTACK)
	end)
	c:RegisterEffect(f)
end
