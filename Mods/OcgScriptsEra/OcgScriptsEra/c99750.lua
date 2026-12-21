local s,id,S=c99750,99750,Era.Slime
local function recycle(c)
	return c:IsSetCard(SET_SLIME) and c:IsAbleToDeckAsCost()
end
function s.initial_effect(c)
	local q=S.effect(c,0,EFFECT_TYPE_QUICK_O,LOCATION_SZONE,EVENT_FREE_CHAIN,CATEGORY_TOGRAVE,s.remove)
	q:SetCost(s.cost)
	q:SetTarget(S.sendTarget)
	-- Flipping the Trap can include the same once-per-turn removal.
	local a=S.effect(c,0,EFFECT_TYPE_ACTIVATE,nil,EVENT_FREE_CHAIN,nil,function(e,tp)
		if e:GetLabel()==1 then s.remove(e,tp) end
	end,"unlimited")
	a:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return true end
		e:SetLabel(0)
		if q:CheckCountLimit(tp) and s.cost(q,tp,eg,ep,ev,re,r,rp,0) and S.sendTarget(q,tp,eg,ep,ev,re,r,rp,0)
			and Duel.SelectYesNo(tp,aux.Stringid(id,0)) then
			q:UseCountLimit(tp)
			e:SetLabel(1)
			s.cost(e,tp,eg,ep,ev,re,r,rp,1)
			S.sendTarget(e,tp,eg,ep,ev,re,r,rp,1)
		end
	end)
	local h=S.effect(c,1,EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F,LOCATION_SZONE,EVENT_PHASE+PHASE_END,CATEGORY_RECOVER,function(e,tp)
		if c:IsRelateToEffect(e) then Duel.Recover(tp,1000*S.count(tp),REASON_EFFECT) end
	end)
	h:SetCondition(function(e,tp) return S.count(tp)>0 end)
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(recycle,tp,LOCATION_GRAVE,0,3,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local g=Duel.SelectMatchingCard(tp,recycle,tp,LOCATION_GRAVE,0,3,3,nil)
	Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,REASON_COST)
end
function s.remove(e,tp)
	if e:GetHandler():IsRelateToEffect(e) and S.sendOpponent(tp) and S.hasGY(tp) and Duel.SelectYesNo(tp,aux.Stringid(id,2)) then
		Duel.BreakEffect()
		S.fromGY(e,tp,300)
	end
end
