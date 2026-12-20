-- Remedial Knights Hanae
local s,id=GetID()
local tr=Era.Trinity
function s.initial_effect(c)
	c:RegisterEffect(tr.effect(c,1,tr.watch,EVENT_SPSUMMON_SUCCESS,LOCATION_HAND,s.summon,tr.canSelf,s.revived))
	c:RegisterEffect(tr.effect(c,2,tr.watch,EVENT_TO_DECK,LOCATION_MZONE,s.recruit,s.canRecruit,s.returned))
end
function s.revived(e,tp,eg) return Duel.GetTurnPlayer()==tp and tr.hasRevival(e,tp,eg) end
function s.shuffle(c) return c:IsFaceup() and tr.fromGY(c) and c:IsAbleToDeck() end
function s.summon(e,tp)
	if tr.self(e,tp) and Duel.IsExistingMatchingCard(s.shuffle,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil)
		and Duel.SelectYesNo(tp,aux.Stringid(id,2)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
		Duel.SendtoDeck(Duel.SelectMatchingCard(tp,s.shuffle,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil),nil,SEQ_DECKSHUFFLE,REASON_EFFECT)
	end
end
function s.returned(e,tp,eg) return eg:IsExists(Card.IsPreviousLocation,1,nil,LOCATION_ONFIELD) end
function s.filter(c,e,tp)
	return c:IsSetCard(Era.SET_TRINITY) and not c:IsSetCard(Era.SET_REMEDIALKNIGHTS)
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP_DEFENSE)
end
function s.canRecruit(e,tp)
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_DECK,0,1,nil,e,tp)
end
function s.recruit(e,tp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local tc=Duel.SelectMatchingCard(tp,s.filter,tp,LOCATION_DECK,0,1,1,nil,e,tp):GetFirst()
	if tc and Duel.SpecialSummonStep(tc,0,tp,tp,false,false,POS_FACEUP_DEFENSE) then
		tr.negate(e:GetHandler(),tc)
		Duel.SpecialSummonComplete()
	end
end
