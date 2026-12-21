--79621 強欲な淫壺 (Pot of Lust)
local s,id=GetID()
function s.initial_effect(c)
	--① OPT: Check if the sex AP is accepted against opponent duelist:
	--   - If accepted: run interactive simplified sex event; if opponent climaxes -> draw 2, else banish 3 random cards from Extra Deck.
	--   - If not accepted (e.g. disallowed pairing or bot/dummy): resolve via non-NSFW fallback & coin toss (heads draw 2, tails banish 3 random from Extra Deck).
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_DRAW+CATEGORY_REMOVE+CATEGORY_COIN)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsPlayerCanDraw(tp,2) end
	Duel.SetOperationInfo(0,CATEGORY_DRAW,nil,0,tp,2)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local accepted=Era.Get("pot_of_lust_sex_accepted",tp,0)>=1
	local climax=false
	if accepted then
		Era.Trigger(c,"lust_pot",nil,1,c)
		local outcome=Era.Get("pot_of_lust_climax",tp,0)
		if outcome>0 then
			climax=true
		elseif outcome<0 then
			climax=false
		else
			climax=(Duel.TossCoin(tp,1)==1)
		end
	else
		Era.Trigger(c,"lust_pot",nil,0,c)
		climax=(Duel.TossCoin(tp,1)==1)
	end
	if climax then
		Duel.Draw(tp,2,REASON_EFFECT)
	else
		local exg=Duel.GetMatchingGroup(Card.IsAbleToRemove,tp,LOCATION_EXTRA,0,nil)
		if #exg>0 then
			local rg=exg:RandomSelect(tp,math.min(3,#exg))
			Duel.Remove(rg,POS_FACEUP,REASON_EFFECT)
		end
	end
end
