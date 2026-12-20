--Waterkin Lewdgear - Semen Boots (水眷淫装-精液ブーツ, 51964)
function c51964.initial_effect(c)
	--① HOPT: Quick-Play -> send 1 "Waterkin" monster you control to GY, SS 1 "Lewd-Song Waterkin" Link from Extra Deck ignoring conditions (as Link Summon)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(51964,0))
	e1:SetCategory(CATEGORY_TOGRAVE+CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_END_PHASE)
	e1:SetCountLimit(1,51964+EFFECT_COUNT_CODE_OATH)
	e1:SetTarget(c51964.sptg)
	e1:SetOperation(c51964.spop)
	c:RegisterEffect(e1)
	--② SOPT Quick Effect while equipped: send this card to GY -> shuffle 1 opponent card into Deck (non-targeting)
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(51964,1))
	e2:SetCategory(CATEGORY_TODECK)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_SZONE)
	e2:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_END_PHASE)
	e2:SetCountLimit(1)
	e2:SetCondition(c51964.tdcon)
	e2:SetCost(c51964.tdcost)
	e2:SetTarget(c51964.tdtg)
	e2:SetOperation(c51964.tdop)
	c:RegisterEffect(e2)
end
function c51964.tgfilter(c,e,tp)
	return c:IsFaceup() and c:IsSetCard(SET_WATERKIN) and c:IsType(TYPE_MONSTER) and c:IsAbleToGrave()
		and Duel.IsExistingMatchingCard(c51964.spfilter,tp,LOCATION_EXTRA,0,1,nil,e,tp,c)
end
function c51964.spfilter(c,e,tp,mc)
	return c:IsSetCard(SET_LEWD_SONG_WATERKIN) and c:IsType(TYPE_LINK)
		and Duel.GetLocationCountFromEx(tp,tp,mc,c)>0
		and c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_LINK,tp,true,false)
end
function c51964.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c51964.tgfilter,tp,LOCATION_MZONE,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,tp,LOCATION_MZONE)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA)
end
function c51964.spop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local tg=Duel.SelectMatchingCard(tp,c51964.tgfilter,tp,LOCATION_MZONE,0,1,1,nil,e,tp)
	local mc=tg:GetFirst()
	if not mc or Duel.SendtoGrave(mc,REASON_EFFECT)==0 or not mc:IsLocation(LOCATION_GRAVE) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local sg=Duel.SelectMatchingCard(tp,c51964.spfilter,tp,LOCATION_EXTRA,0,1,1,nil,e,tp,nil)
	local sc=sg:GetFirst()
	if sc and Duel.SpecialSummon(sc,SUMMON_TYPE_LINK,tp,tp,true,false,POS_FACEUP)>0 then
		sc:CompleteProcedure()
	end
end
function c51964.tdcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():GetEquipTarget()~=nil
end
function c51964.tdcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsAbleToGraveAsCost() end
	Duel.SendtoGrave(c,REASON_COST)
end
function c51964.tdtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsAbleToDeck,tp,0,LOCATION_ONFIELD,1,nil) end
	local g=Duel.GetMatchingGroup(Card.IsAbleToDeck,tp,0,LOCATION_ONFIELD,nil)
	Duel.SetOperationInfo(0,CATEGORY_TODECK,g,1,0,0)
end
function c51964.tdop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local g=Duel.SelectMatchingCard(tp,Card.IsAbleToDeck,tp,0,LOCATION_ONFIELD,1,1,nil)
	if #g>0 then
		Duel.HintSelection(g)
		Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)
	end
end
