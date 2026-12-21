-- WoⱤꓤdline Draco
local s,id=GetID()
local R=Era.Rogue
function s.initial_effect(c)
	R.starter(c,false,s.recycle)
	R.materialTrigger(c,s.target,s.excavate)
end
function s.recycle(e,tp)
	local g=Duel.GetMatchingGroup(function(c)
		return c:IsSetCard(SET_GRENDIOS) and c:IsExtraDeckMonster() and c:IsAbleToDeck()
	end,tp,LOCATION_GRAVE,0,nil)
	if #g>0 and Duel.SelectYesNo(tp,aux.Stringid(id,2)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
		Duel.SendtoDeck(g:Select(tp,1,1,nil),nil,SEQ_DECKSHUFFLE,REASON_EFFECT)
	end
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetFieldGroupCount(tp,LOCATION_DECK,0)>=5 end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
end
function s.excavate(e,tp)
	if Duel.GetFieldGroupCount(tp,LOCATION_DECK,0)<5 then return end
	local g=Duel.GetDecktopGroup(tp,5)
	Duel.ConfirmCards(1-tp,g)
	R.take(tp,g:Filter(function(c) return R.rogue(c) and c:IsAbleToHand() end,nil))
	Duel.ShuffleDeck(tp)
end
