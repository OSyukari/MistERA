--EcM Matching (79725)
local s,id=GetID()
function s.initial_effect(c)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_NEGATE+CATEGORY_DESTROY)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_CHAINING)
	e1:SetProperty(EFFECT_FLAG_DAMAGE_STEP+EFFECT_FLAG_DAMAGE_CAL)
	e1:SetCondition(s.condition)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end
function s.condition(e,tp,eg,ep,ev,re,r,rp)
	return ep==1-tp and re:IsActiveType(TYPE_MONSTER) and Duel.IsChainNegatable(ev)
end
function s.tdfilter(c)
	return c:IsFaceup() and Era.EcM.IsMonsterCard(c) and c:IsAbleToDeck()
end
function s.femfilter(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	local rc=re:GetHandler()
	if chk==0 then
		if Era.IsFemale(rc) then
			local atk=math.max(0,rc:GetTextAttack())
			return atk==0 or Duel.CheckLPCost(tp,atk)
		elseif Era.IsMale(rc) then
			return Duel.IsExistingMatchingCard(s.tdfilter,tp,LOCATION_ONFIELD,0,1,nil)
		else
			return true
		end
	end
	Duel.SetOperationInfo(0,CATEGORY_NEGATE,eg,1,0,0)
	if not Era.IsFemale(rc) and rc:IsRelateToEffect(re) and rc:IsDestructable() then
		Duel.SetOperationInfo(0,CATEGORY_DESTROY,eg,1,0,0)
	end
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local rc=re:GetHandler()
	local atk=math.max(0,rc:GetTextAttack())
	if Era.IsFemale(rc) then
		if atk>0 then
			if not Duel.CheckLPCost(tp,atk) then return end
			Duel.PayLPCost(tp,atk)
		end
		Era.EcM.TriggerExSex(tp,rc)
		if Duel.NegateActivation(ev) then
			Era.EcM.SendToMyExtra(rc,tp,REASON_EFFECT,true,e:GetHandler())
		end
	elseif Era.IsMale(rc) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
		local g=Duel.SelectMatchingCard(tp,s.tdfilter,tp,LOCATION_ONFIELD,0,1,1,nil)
		local ec=g:GetFirst()
		if not ec or Duel.SendtoDeck(ec,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)==0 then return end
		Era.EcM.TriggerExSex(tp,ec,rc)
		if Duel.NegateActivation(ev) then
			if rc:IsRelateToEffect(re) then Duel.Destroy(eg,REASON_EFFECT) end
			if atk>0 then
				if Duel.CheckLPCost(1-tp,atk) then
					Duel.PayLPCost(1-tp,atk)
				else
					Duel.SetLP(1-tp,0)
				end
			end
		end
		Era.EcM.Powerup(tp,ec:GetOriginalCode(),e:GetHandler())
	else
		local fg=Duel.GetMatchingGroup(s.femfilter,1-tp,LOCATION_DECK+LOCATION_EXTRA,0,nil)
		if #fg>0 and Duel.SelectYesNo(1-tp,aux.Stringid(id,1)) then
			Duel.Hint(HINT_SELECTMSG,1-tp,HINTMSG_CONFIRM)
			local sg=fg:Select(1-tp,1,1,nil)
			local fc=sg:GetFirst()
			if fc then
				Duel.ConfirmCards(tp,fc)
				local fromDeck=fc:IsLocation(LOCATION_DECK)
				Era.EcM.SendToMyExtra(fc,tp,REASON_EFFECT,true,e:GetHandler())
				if fromDeck then Duel.ShuffleDeck(1-tp) end
				return
			end
		end
		if Duel.NegateActivation(ev) and rc:IsRelateToEffect(re) then
			Duel.Destroy(eg,REASON_EFFECT)
		end
	end
end
