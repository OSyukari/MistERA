--Tearlaments Tri-Kaleido (ティアラメンツ・トライカレイド, 41951)
function c41951.initial_effect(c)
	c:EnableReviveLimit()
	--3 "Tearlaments" monsters
	aux.AddFusionProcFunRep(c,aux.FilterBoolFunction(Card.IsFusionSetCard,SET_TEARLAMENTS),3,true)
	--Always treated as "Tearlaments Kaleido-Heart" (28226490)
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e0:SetCode(EFFECT_ADD_CODE)
	e0:SetValue(28226490)
	c:RegisterEffect(e0)
	--Cannot be used as Fusion, Synchro, Xyz, or Link Material while on the field
	local e0b=Effect.CreateEffect(c)
	e0b:SetType(EFFECT_TYPE_SINGLE)
	e0b:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e0b:SetCode(EFFECT_CANNOT_BE_FUSION_MATERIAL)
	e0b:SetValue(1)
	c:RegisterEffect(e0b)
	local e0c=e0b:Clone()
	e0c:SetCode(EFFECT_CANNOT_BE_SYNCHRO_MATERIAL)
	c:RegisterEffect(e0c)
	local e0d=e0b:Clone()
	e0d:SetCode(EFFECT_CANNOT_BE_XYZ_MATERIAL)
	c:RegisterEffect(e0d)
	local e0e=e0b:Clone()
	e0e:SetCode(EFFECT_CANNOT_BE_LINK_MATERIAL)
	c:RegisterEffect(e0e)
	--① HOPT: If Special Summoned, or if a "Tearlaments" card is sent to your GY by effect while on field -> shuffle 1 opp card into Deck
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(41951,0))
	e1:SetCategory(CATEGORY_TODECK)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCountLimit(1,41951)
	e1:SetTarget(c41951.tdtg)
	e1:SetOperation(c41951.tdop)
	c:RegisterEffect(e1)
	local e1b=Effect.CreateEffect(c)
	e1b:SetDescription(aux.Stringid(41951,0))
	e1b:SetCategory(CATEGORY_TODECK)
	e1b:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e1b:SetProperty(EFFECT_FLAG_DELAY)
	e1b:SetCode(EVENT_TO_GRAVE)
	e1b:SetRange(LOCATION_MZONE)
	e1b:SetCountLimit(1,41951)
	e1b:SetCondition(c41951.tdcon)
	e1b:SetTarget(c41951.tdtg)
	e1b:SetOperation(c41951.tdop)
	c:RegisterEffect(e1b)
	--② Once per Duel: If sent from field to GY -> SS 1 "Tearlaments Kaleido-Heart" from GY, and send 1 "Tearlaments" card from Deck to GY
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(41951,1))
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_TOGRAVE)
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_TO_GRAVE)
	e2:SetCountLimit(1,41951+100000+EFFECT_COUNT_CODE_DUEL)
	e2:SetCondition(c41951.revcon)
	e2:SetTarget(c41951.revtg)
	e2:SetOperation(c41951.revop)
	c:RegisterEffect(e2)
end
function c41951.cfilter(c,tp)
	return c:IsSetCard(SET_TEARLAMENTS) and c:IsReason(REASON_EFFECT) and c:IsControler(tp)
end
function c41951.tdcon(e,tp,eg,ep,ev,re,r,rp)
	return eg:IsExists(c41951.cfilter,1,nil,tp)
end
function c41951.tdtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsAbleToDeck,tp,0,LOCATION_ONFIELD,1,nil) end
	local g=Duel.GetMatchingGroup(Card.IsAbleToDeck,tp,0,LOCATION_ONFIELD,nil)
	Duel.SetOperationInfo(0,CATEGORY_TODECK,g,1,0,0)
end
function c41951.tdop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local g=Duel.SelectMatchingCard(tp,Card.IsAbleToDeck,tp,0,LOCATION_ONFIELD,1,1,nil)
	if #g>0 then
		Duel.HintSelection(g)
		Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)
	end
end
function c41951.revcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsPreviousLocation(LOCATION_ONFIELD)
end
function c41951.spfilter(c,e,tp)
	return c:IsCode(28226490) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function c41951.tgfilter(c)
	return c:IsSetCard(SET_TEARLAMENTS) and c:IsAbleToGrave()
end
function c41951.revtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(c41951.spfilter,tp,LOCATION_GRAVE,0,1,nil,e,tp)
		and Duel.IsExistingMatchingCard(c41951.tgfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_GRAVE)
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,tp,LOCATION_DECK)
end
function c41951.revop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c41951.spfilter),tp,LOCATION_GRAVE,0,1,1,nil,e,tp)
	if #g>0 and Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP)>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
		local tg=Duel.SelectMatchingCard(tp,c41951.tgfilter,tp,LOCATION_DECK,0,1,1,nil)
		if #tg>0 then
			Duel.SendtoGrave(tg,REASON_EFFECT)
		end
	end
end
