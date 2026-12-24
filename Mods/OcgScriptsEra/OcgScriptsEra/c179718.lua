-- E.R.ANSOM Card Lock (generated Continuous Spell)
local s,id=GetID()
function s.initial_effect(c)
	-- ① Cannot be destroyed by card effects, cannot be targeted by opponent's effects, and locks chosen card's effects
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e1:SetRange(LOCATION_SZONE)
	e1:SetCode(EFFECT_INDESTRUCTABLE_EFFECT)
	e1:SetValue(1)
	c:RegisterEffect(e1)
	local e2=e1:Clone()
	e2:SetCode(EFFECT_CANNOT_BE_EFFECT_TARGET)
	e2:SetValue(aux.tgoval)
	c:RegisterEffect(e2)
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_FIELD)
	e3:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e3:SetCode(EFFECT_CANNOT_ACTIVATE)
	e3:SetRange(LOCATION_SZONE)
	e3:SetTargetRange(1,0)
	e3:SetValue(s.aclimit)
	c:RegisterEffect(e3)
	-- ② OPT Main Phase: banish 4 MC Normal Spells from GY to vanish this card; else generate 2 random MC Normal Spells to hand
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_IGNITION)
	e4:SetRange(LOCATION_SZONE)
	e4:SetCountLimit(1)
	e4:SetOperation(s.unlockop)
	c:RegisterEffect(e4)
	-- ③ If this face-up card leaves the field by any method other than vanishing: opponent steals 1 card from controller's hand or Deck
	local e5=Effect.CreateEffect(c)
	e5:SetCategory(CATEGORY_TOHAND)
	e5:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_F)
	e5:SetCode(EVENT_LEAVE_FIELD)
	e5:SetCondition(s.stealcon)
	e5:SetOperation(s.stealop)
	c:RegisterEffect(e5)
end
function s.aclimit(e,re,tp)
	local code=e:GetHandler():GetFlagEffectLabel(179718)
	return code and code>0 and re:GetHandler():IsCode(code)
end
function s.mcfilter(c)
	return Era.MC.normal(c) and c:IsAbleToRemove()
end
function s.unlockop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local g=Duel.GetMatchingGroup(s.mcfilter,tp,LOCATION_GRAVE,0,nil)
	if #g>=4 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
		local rg=g:Select(tp,4,4,nil)
		if Duel.Remove(rg,POS_FACEUP,REASON_EFFECT)==4 and c:IsRelateToEffect(e) then
			Duel.SendtoDeck(c,nil,-2,REASON_EFFECT)
		end
	else
		Era.MC.create(tp,LOCATION_HAND,2,Era.MC.standard)
	end
end
function s.stealcon(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	return c:IsPreviousPosition(POS_FACEUP)
		and c:IsLocation(LOCATION_GRAVE+LOCATION_REMOVED+LOCATION_HAND+LOCATION_DECK+LOCATION_EXTRA)
end
function s.stealop(e,tp,eg,ep,ev,re,r,rp)
	local opp=1-tp
	local g=Duel.GetMatchingGroup(Card.IsAbleToHand,opp,0,LOCATION_HAND+LOCATION_DECK,nil)
	if #g==0 then return end
	Duel.ConfirmCards(opp,g)
	Duel.Hint(HINT_SELECTMSG,opp,HINTMSG_ATOHAND)
	local sc=g:Select(opp,1,1,nil):GetFirst()
	if not sc then return end
	local fromDeck=sc:IsLocation(LOCATION_DECK)
	local stolen=Era.StealOwnership(opp,sc)
	if stolen then
		Duel.SendtoHand(stolen,opp,REASON_EFFECT)
		Duel.ConfirmCards(tp,stolen)
	end
	if fromDeck then Duel.ShuffleDeck(tp) end
end
