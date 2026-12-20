--99607 精力増強剤スーパーＺ (Stamina Enhancer Super Z)
local s,id=GetID()
function s.initial_effect(c)
	--① Both players (activator first) shuffle up to 6 cards from their opponent's GY into the Deck; that opponent gains 500 LP per card returned and draws 1 per 2 cards returned
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TODECK+CATEGORY_RECOVER+CATEGORY_DRAW)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsAbleToDeck,tp,LOCATION_GRAVE,LOCATION_GRAVE,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TODECK,nil,1,PLAYER_ALL,LOCATION_GRAVE)
end
function s.do_player(chooser,targetPlayer,c)
	local g=Duel.GetMatchingGroup(aux.NecroValleyFilter(Card.IsAbleToDeck),targetPlayer,LOCATION_GRAVE,0,nil)
	if #g==0 then return end
	Duel.Hint(HINT_SELECTMSG,chooser,HINTMSG_TODECK)
	local sg=g:Select(chooser,1,math.min(6,#g),nil)
	if #sg>0 then
		local ct=Duel.SendtoDeck(sg,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)
		if ct>0 then
			Duel.Recover(targetPlayer,ct*500,REASON_EFFECT)
			local dr=math.floor(ct/2)
			if dr>0 then Duel.Draw(targetPlayer,dr,REASON_EFFECT) end
			Era.Trigger(c,"superz",nil,ct,c)
		end
	end
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	s.do_player(tp,1-tp,c)
	s.do_player(1-tp,tp,c)
end
