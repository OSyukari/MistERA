--79621 強欲な淫壺 (Pot of Lust)
local s,id=GetID()
function s.initial_effect(c)
	--① OPT (only if opponent is a female duelist): climax check -> Yes: draw 2; No: banish 3 random cards from your Extra Deck
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_DRAW+CATEGORY_REMOVE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetCondition(s.condition)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.condition(e,tp,eg,ep,ev,re,r,rp)
	return Era.IsFemaleOpponentDuelist(tp)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsPlayerCanDraw(tp,2) end
	Duel.SetOperationInfo(0,CATEGORY_DRAW,nil,0,tp,2)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local climax=Duel.TossCoin(tp,1)==1
	Era.Trigger(c,"lust_pot",nil,climax and 1 or 0,c)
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
