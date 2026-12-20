--Joy-Song Waterkin - Merrli (歡歌水眷-メイルゥ, 15952)
function c15952.initial_effect(c)
	--① HOPT: Hand Ignition -> SS if no monsters or only "Waterkin" monsters
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(15952,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_HAND)
	e1:SetCountLimit(1,15952)
	e1:SetCondition(c15952.spcon)
	e1:SetTarget(c15952.sptg)
	e1:SetOperation(c15952.spop)
	c:RegisterEffect(e1)
	--② HOPT: On Normal/Special Summon -> send 1 "Waterkin Lewdgear" Spell from Deck to GY
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(15952,1))
	e2:SetCategory(CATEGORY_TOGRAVE)
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_SUMMON_SUCCESS)
	e2:SetCountLimit(1,15952+100000)
	e2:SetTarget(c15952.tgtg)
	e2:SetOperation(c15952.tgop)
	c:RegisterEffect(e2)
	local e2b=e2:Clone()
	e2b:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(e2b)
	--③ SOPT: Main Phase -> equip 1 "Waterkin Lewdgear" Spell from GY to this card
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(15952,2))
	e3:SetCategory(CATEGORY_EQUIP)
	e3:SetType(EFFECT_TYPE_IGNITION)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1)
	e3:SetTarget(c15952.eqtg)
	e3:SetOperation(c15952.eqop)
	c:RegisterEffect(e3)
end
function c15952.nonwk(c)
	return c:IsFacedown() or not c:IsSetCard(SET_WATERKIN)
end
function c15952.spcon(e,tp,eg,ep,ev,re,r,rp)
	return not Duel.IsExistingMatchingCard(c15952.nonwk,tp,LOCATION_MZONE,0,1,nil)
end
function c15952.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function c15952.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) then
		Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)
	end
end
function c15952.tgfilter(c)
	return c:IsSetCard(SET_WATERKIN_LEWDGEAR) and c:IsType(TYPE_SPELL) and c:IsAbleToGrave()
end
function c15952.tgtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c15952.tgfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,tp,LOCATION_DECK)
end
function c15952.tgop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g=Duel.SelectMatchingCard(tp,c15952.tgfilter,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 then
		Duel.SendtoGrave(g,REASON_EFFECT)
	end
end
function c15952.eqtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(Era.WaterKinEquipFilter,tp,LOCATION_GRAVE,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,nil,1,tp,LOCATION_GRAVE)
end
function c15952.eqop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or c:IsFacedown() or Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(Era.WaterKinEquipFilter),tp,LOCATION_GRAVE,0,1,1,nil)
	if #g>0 then
		Era.WaterKinEquip(tp,c,g:GetFirst(),false)
	end
end
