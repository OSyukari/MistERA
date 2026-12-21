local s,id,S=c39750,39750,Era.Slime
function s.initial_effect(c)
	local e=S.effect(c,0,EFFECT_TYPE_IGNITION,LOCATION_HAND,nil,CATEGORY_SPECIAL_SUMMON+CATEGORY_TOGRAVE,s.hatch)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
			and Duel.IsExistingMatchingCard(Card.IsAbleToGrave,tp,LOCATION_HAND,0,1,c)
			and Duel.IsExistingMatchingCard(s.egg,tp,LOCATION_DECK,0,1,nil,e,tp) end
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_DECK)
	end)
	local r=S.effect(c,1,EFFECT_TYPE_IGNITION,LOCATION_GRAVE,nil,CATEGORY_TOHAND,function(e,tp)
		if not c:IsRelateToEffect(e) then return end
		local tc=S.choose(tp,Era.IsSeedbed,LOCATION_ONFIELD,LOCATION_ONFIELD)
		if tc then
			Era.Trigger(c,"slime_birth",tc,100)
			S.add(tp,c)
		end
	end)
	r:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return c:IsAbleToHand() and S.count(tp)>0 end
		Duel.SetOperationInfo(0,CATEGORY_TOHAND,c,1,tp,LOCATION_GRAVE)
	end)
end
function s.egg(c,e,tp)
	return not c:IsCode(id) and S.small(c,e,tp)
end
function s.hatch(e,tp)
	local c=e:GetHandler()
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	local tc=S.choose(tp,s.egg,LOCATION_DECK,0,HINTMSG_SPSUMMON,e,tp)
	if not tc or Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP)==0 then return end
	Duel.BreakEffect()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g=Duel.SelectMatchingCard(tp,Card.IsAbleToGrave,tp,LOCATION_HAND,0,1,1,c)
	if #g>0 and Duel.SendtoGrave(g,REASON_EFFECT)>0 and c:IsRelateToEffect(e) and c:IsLocation(LOCATION_HAND) then
		Duel.SendtoGrave(c,REASON_EFFECT)
	end
end
