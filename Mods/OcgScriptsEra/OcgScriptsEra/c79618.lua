--79618 好色な番兵 (Lustful Sentry)
local s,id=GetID()
function s.initial_effect(c)
	--① Look at opponent's hand and choose 1 card: Female -> add to YOUR hand; non-Female -> return to bottom of owner's Deck and both players draw 1
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_TODECK+CATEGORY_DRAW)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetFieldGroupCount(tp,0,LOCATION_HAND)>0 end
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local hg=Duel.GetFieldGroup(tp,0,LOCATION_HAND)
	if #hg==0 then return end
	Duel.ConfirmCards(tp,hg)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SELECT)
	local tc=hg:Select(tp,1,1,nil):GetFirst()
	if not tc then Duel.ShuffleHand(1-tp) return end
	if Era.IsFemale(tc) then
		Duel.SendtoHand(tc,tp,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,tc)
		Era.Trigger(c,"steal_female",tc,0,c)
	else
		if Duel.SendtoDeck(tc,nil,SEQ_DECKBOTTOM,REASON_EFFECT)>0 then
			Duel.Draw(1-tp,1,REASON_EFFECT)
			Duel.Draw(tp,1,REASON_EFFECT)
		end
	end
	Duel.ShuffleHand(1-tp)
end
