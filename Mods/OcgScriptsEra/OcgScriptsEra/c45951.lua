--Lewd-Song Waterkin - Merrli (淫歌水眷-メイルゥ, 45951)
function c45951.initial_effect(c)
	c:EnableReviveLimit()
	--Link Summon: 1 "Joy-Song Waterkin" monster
	aux.AddLinkProcedure(c,c45951.matfilter,1,1)
	--① HOPT: If Link Summoned -> send 2 "Waterkin Lewdgear" Spells from Deck to GY
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(45951,0))
	e1:SetCategory(CATEGORY_TOGRAVE)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCountLimit(1,45951)
	e1:SetCondition(c45951.tgcon)
	e1:SetTarget(c45951.tgtg)
	e1:SetOperation(c45951.tgop)
	c:RegisterEffect(e1)
	--② HOPT: Main Phase -> equip up to 2 "Waterkin Lewdgear" Spells from GY to this card
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(45951,1))
	e2:SetCategory(CATEGORY_EQUIP)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,45951+100000)
	e2:SetTarget(c45951.eqtg)
	e2:SetOperation(c45951.eqop)
	c:RegisterEffect(e2)
end
function c45951.matfilter(c)
	return c:IsLinkSetCard(SET_JOY_SONG_WATERKIN)
end
function c45951.tgcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsSummonType(SUMMON_TYPE_LINK)
end
function c45951.tgfilter(c)
	return c:IsSetCard(SET_WATERKIN_LEWDGEAR) and c:IsType(TYPE_SPELL) and c:IsAbleToGrave()
end
function c45951.tgtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c45951.tgfilter,tp,LOCATION_DECK,0,2,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,2,tp,LOCATION_DECK)
end
function c45951.tgop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g=Duel.SelectMatchingCard(tp,c45951.tgfilter,tp,LOCATION_DECK,0,2,2,nil)
	if #g>0 then
		Duel.SendtoGrave(g,REASON_EFFECT)
	end
end
function c45951.eqtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(Era.WaterKinEquipFilter,tp,LOCATION_GRAVE,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,nil,1,tp,LOCATION_GRAVE)
end
function c45951.eqop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or c:IsFacedown() then return end
	local sz=Duel.GetLocationCount(tp,LOCATION_SZONE)
	local ft=math.min(2,sz)
	if ft<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(Era.WaterKinEquipFilter),tp,LOCATION_GRAVE,0,1,ft,nil)
	for ec in aux.Next(g) do
		if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then break end
		Era.WaterKinEquip(tp,c,ec,false)
	end
end
