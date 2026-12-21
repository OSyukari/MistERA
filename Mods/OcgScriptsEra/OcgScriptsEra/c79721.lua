--EcM Negotiation (79721)
local s,id=GetID()
function s.initial_effect(c)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_RECOVER+CATEGORY_DRAW+CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end
function s.oppfilter(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and (c:IsLocation(LOCATION_HAND) or c:IsFaceup())
end
function s.thfilter(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and c:IsAbleToHand()
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local hg=Duel.GetFieldGroup(tp,0,LOCATION_HAND)
	if #hg>0 then Duel.ConfirmCards(tp,hg) end
	local og=Duel.GetMatchingGroup(s.oppfilter,tp,0,LOCATION_HAND+LOCATION_MZONE,nil)
	local accepted=false
	if #og>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SELECT)
		local tc=og:Select(tp,1,1,nil):GetFirst()
		if tc and Duel.IsPlayerCanDraw(1-tp,1) and Duel.SelectYesNo(1-tp,aux.Stringid(id,1)) then
			accepted=true
			local atk=math.max(0,tc:GetTextAttack())
			if atk>0 then Duel.Recover(1-tp,atk,REASON_EFFECT) end
			Duel.Draw(1-tp,1,REASON_EFFECT)
			Era.NotifyCards(tp,nil,{tc})
			Stage.Notify("duel:79721:negotiate",tp,0,0,1,Era.OriginOwner(tc),Era.OriginCode(tc))
			Era.EcM.SendToMyExtra(tc,tp,REASON_EFFECT,true,e:GetHandler())
		end
	end
	if #hg>0 then Duel.ShuffleHand(1-tp) end
	if not accepted then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local g=Duel.SelectMatchingCard(tp,s.thfilter,tp,LOCATION_DECK,0,1,1,nil)
		if #g>0 then
			Duel.SendtoHand(g,nil,REASON_EFFECT)
			Duel.ConfirmCards(1-tp,g)
		end
		Duel.Recover(tp,3000,REASON_EFFECT)
	end
end
