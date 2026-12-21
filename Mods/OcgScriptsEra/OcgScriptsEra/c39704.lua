local s,id,T=c39704,39704,Era.Tentacle
function s.initial_effect(c)
	T.summon(c,1,s.boost,function(e,tp) return Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_DECK,0,1,nil) end)
	T.effect(c,2,EFFECT_TYPE_IGNITION,nil,LOCATION_MZONE,s.activate,
		function(e,tp) return Duel.IsExistingMatchingCard(Card.IsCode,tp,LOCATION_DECK,0,1,nil,99700) end,nil,s.cost)
end
function s.filter(c) return T.monster(c) and not c:IsCode(id) and c:IsAbleToGrave() end
function s.boost(e,tp)
	local c=e:GetHandler()
	local tc=T.select(tp,HINTMSG_TOGRAVE,s.filter,LOCATION_DECK,0,1,1,nil):GetFirst()
	if tc and Duel.SendtoGrave(tc,REASON_EFFECT)>0 and tc:IsLocation(LOCATION_GRAVE)
		and c:IsRelateToEffect(e) and c:IsFaceup() then T.apply(c,c,EFFECT_UPDATE_ATTACK,tc:GetLevel()*200) end
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0 and c:IsCanBePlacedOnField(tp) end
	Era.PlaceSeedbed(c,tp)
end
function s.activate(e,tp)
	local tc=Duel.GetFirstMatchingCard(Card.IsCode,tp,LOCATION_DECK,0,nil,99700)
	if not tc then return end
	local fc=Duel.GetFieldCard(tp,LOCATION_FZONE,0)
	if fc then Duel.SendtoGrave(fc,REASON_RULE) Duel.BreakEffect() end
	Duel.MoveToField(tc,tp,tp,LOCATION_FZONE,POS_FACEUP,true)
end
