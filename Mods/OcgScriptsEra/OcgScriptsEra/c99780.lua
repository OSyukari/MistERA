--マルコシアスの悪霊 (99780)
local s,id=c99780,99780
function s.initial_effect(c)
	--① Activate: SS this card as a Normal Tuner Monster (Fiend/LIGHT/Lv4/900/900/Male) in Defense & opp gains 800 LP;
	--   optional: immediately Synchro Summon 1 "Catharsister" Synchro Monster using monsters you control
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_RECOVER)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_MAIN_END)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	--② While face-up in S/T Zone: neither player can banish your cards
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD)
	e2:SetCode(EFFECT_CANNOT_REMOVE)
	e2:SetRange(LOCATION_SZONE)
	e2:SetTargetRange(LOCATION_ONFIELD+LOCATION_GRAVE+LOCATION_HAND+LOCATION_DECK+LOCATION_EXTRA,0)
	e2:SetCondition(s.bancon)
	e2:SetTarget(aux.TRUE)
	c:RegisterEffect(e2)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsPlayerCanSpecialSummonMonster(tp,id,SET_EVIL_SPIRIT,TYPE_MONSTER+TYPE_NORMAL+TYPE_TUNER,900,900,4,RACE_FIEND,ATTRIBUTE_LIGHT,POS_FACEUP_DEFENSE) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,e:GetHandler(),1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_RECOVER,nil,0,1-tp,800)
end
function s.synfilter(c)
	return c:IsSetCard(SET_CATHARSISTER) and c:IsSynchroSummonable(nil)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 or not c:IsRelateToEffect(e) then return end
	if not Duel.IsPlayerCanSpecialSummonMonster(tp,id,SET_EVIL_SPIRIT,TYPE_MONSTER+TYPE_NORMAL+TYPE_TUNER,900,900,4,RACE_FIEND,ATTRIBUTE_LIGHT,POS_FACEUP_DEFENSE) then return end
	c:AddMonsterAttribute(TYPE_NORMAL+TYPE_TUNER,ATTRIBUTE_LIGHT,RACE_FIEND,4,900,900)
	if Duel.SpecialSummonStep(c,0,tp,tp,true,false,POS_FACEUP_DEFENSE) then
		Era.SetGender(c,c,ERA_GENDER_MALE)
		Duel.SpecialSummonComplete()
		Duel.Recover(1-tp,800,REASON_EFFECT)
		Era.Trigger(c,"manifest",nil,0,c)
		local g=Duel.GetMatchingGroup(s.synfilter,tp,LOCATION_EXTRA,0,nil)
		if #g>0 and Duel.SelectYesNo(tp,aux.Stringid(id,1)) then
			Duel.BreakEffect()
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
			local sg=g:Select(tp,1,1,nil)
			Duel.SynchroSummon(tp,sg:GetFirst(),nil)
		end
	end
end
function s.bancon(e)
	return e:GetHandler():IsFaceup() and e:GetHandler():IsLocation(LOCATION_SZONE)
end
