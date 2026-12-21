local s,id,T=c79770,79770,Era.Tentacle
function s.initial_effect(c)
	T.effect(c,1,EFFECT_TYPE_ACTIVATE,EVENT_FREE_CHAIN,nil,s.summon,s.ready,nil,s.cost)
	T.effect(c,2,EFFECT_TYPE_IGNITION,nil,LOCATION_GRAVE,s.returnCards,s.canReturn,nil,s.banish)
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsDiscardable,tp,LOCATION_HAND,0,1,e:GetHandler()) end
	Duel.DiscardHand(tp,Card.IsDiscardable,1,1,REASON_COST+REASON_DISCARD,e:GetHandler())
end
function s.filter(c,e,tp) return T.monster(c) and c:IsLevelBelow(4) and c:IsCanBeSpecialSummoned(e,0,tp,false,false) end
function s.ready(e,tp)
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_DECK,0,1,nil,e,tp)
end
function s.summon(e,tp)
	if s.ready(e,tp) then Duel.SpecialSummon(T.select(tp,HINTMSG_SPSUMMON,s.filter,LOCATION_DECK,0,1,1,nil,e,tp),0,tp,tp,false,false,POS_FACEUP) end
end
function s.banish(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():IsAbleToRemoveAsCost() end
	Duel.Remove(e:GetHandler(),POS_FACEUP,REASON_COST)
end
function s.toDeck(c) return T.card(c) and c:IsAbleToDeck() end
function s.canReturn(e,tp) return Duel.IsExistingMatchingCard(s.toDeck,tp,LOCATION_GRAVE,0,3,e:GetHandler()) end
function s.returnCards(e,tp)
	if not s.canReturn(e,tp) then return end
	local g=T.select(tp,HINTMSG_TODECK,s.toDeck,LOCATION_GRAVE,0,3,3,e:GetHandler())
	if Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)~=3 or Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	local tc=T.select(tp,HINTMSG_TOFIELD,Era.FemaleFilter,0,LOCATION_MZONE,0,1,nil):GetFirst()
	if tc and Era.PlaceSeedbed(tc,tp) then Era.Trigger(e:GetHandler(),"egg_seedbed",tc) end
end
